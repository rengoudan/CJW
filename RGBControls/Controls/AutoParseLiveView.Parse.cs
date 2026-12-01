using System.Diagnostics;
using System.Drawing;
using JwShapeCommon;
using JwShapeCommon.ColorInference;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月1日 解析（設定が決まった後の本解析）の過程の表示。
    ///   ・右上は用途の表から「解析の手順」の表に切り替わる（状態・処理・結果。行を押すとそのステップ時点の図形を表示）
    ///   ・ステップが終わるたびに、そのステップで識別した図形（梁の識別なら梁の矩形）を 1 つずつ順に強調して見せる（再生）。
    ///     再生は画面のタイマーで進め、解析のスレッドは待たない。再生 1 回の長さは件数によらず 0.5～1.4 秒
    ///   ・最終補正では梁を 1 本ずつ、梁番号つきで強調する。要確認の梁は要確認の色
    ///   ・解析が終わったら、縮図の梁にマウスを置くと梁番号・長さ・幅・端部を表示し、要確認の行を指す・押すとその梁を示す
    /// </summary>
    public sealed partial class AutoParseLiveView
    {
        /// <summary>要確認の梁の色。</summary>
        static readonly Color CheckColor = Color.FromArgb(214, 0, 120);

        private readonly ListView _steps;
        private readonly Button _backButton;
        private readonly ToolTip _beamTip = new() { InitialDelay = 0, ReshowDelay = 0, AutoPopDelay = 30000 };

        /// <summary>「解析結果に戻る」が押された（解析が終わった後だけ表示）。</summary>
        public event EventHandler? BackRequested;

        private bool _parseMode;
        private bool _parseDone;
        private string _finalMessage = "";

        /// <summary>ステップ名 → その時点の図形（手順の行を押して振り返る）。</summary>
        private readonly Dictionary<string, RecognizedShapes> _stepShapes = new();
        /// <summary>手順の表で選んだステップの図形（null ＝ 最新）。</summary>
        private RecognizedShapes? _userStepShapes;
        /// <summary>記録で指した行。</summary>
        private AutoParseEvent? _hoverEntry;
        private (RecognizedShapes? Shapes, bool Show, int Hovered) _parseOverlayKey;
        private int _hoverBeam = -1;

        private ListView CreateStepList()
        {
            var lv = new ListView
            {
                Dock = DockStyle.Top,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                Height = 330,
                Visible = false,
            };
            lv.Columns.Add("状態", 100);
            lv.Columns.Add("処理", 150);
            lv.Columns.Add("結果", 170);
            lv.MouseClick += (s, e) => ClickStep(lv.GetItemAt(e.X, e.Y));
            return lv;
        }

        // ── 本解析の開始・進捗・完了 ──

        /// <summary>本解析を始める（試行の表示から切り替える。再解析でも呼ぶ）。</summary>
        public void BeginParse(IReadOnlyList<string> stepNames)
        {
            _parseMode = true;
            _parseDone = false;
            _replayQueue.Clear();
            StopReplay();
            _stepShapes.Clear();
            _userStepShapes = null;
            _backButton.Visible = false;

            _roles.Visible = false;
            _steps.Visible = true;
            _steps.BeginUpdate();
            _steps.Items.Clear();
            foreach (var name in stepNames)
                _steps.Items.Add(new ListViewItem(new[] { "・待機", name, "" }) { ForeColor = SystemColors.GrayText, Tag = name });
            _steps.EndUpdate();
            _steps.AutoResizeColumn(1, ColumnHeaderAutoResizeStyle.ColumnContent);
            _steps.Columns[2].Width = Math.Max(120, _steps.ClientSize.Width - _steps.Columns[0].Width - _steps.Columns[1].Width - 4);

            _liveActive = _userActive = _hoverActive = null;
            ApplyActive();
            _preview.ClearLayers(); // 本解析では識別した図形だけを見せる（色の強調はしない）
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Maximum = Math.Max(1, stepNames.Count);
            _bar.Value = 0;
            _clock.Restart();
            _timer.Start();
            SetPhase("図面を解析しています");
            AddEntry(AutoParseEvent.Info(AutoParsePhase.Trial, "──── この設定で図面を解析します ────"));
            RefreshOverlay();
        }

        /// <summary>JwFileHandle の進捗（UI スレッドで呼ぶ）。</summary>
        public void ApplyParse(ParseProgress p)
        {
            if (IsDisposed || !_parseMode) return;
            if (p.Index < 0 || p.Index >= _steps.Items.Count) return;
            var row = _steps.Items[p.Index];
            (string mark, Color color) = p.Status switch
            {
                ParseStepStatus.Running => ("▶", Color.FromArgb(0x15, 0x65, 0xC0)),
                ParseStepStatus.Done => ("✓", Color.FromArgb(0x2E, 0x7D, 0x32)),
                ParseStepStatus.Warning => ("⚠", Color.FromArgb(0xE6, 0x7E, 0x00)),
                _ => ("✗", Color.FromArgb(0xC6, 0x28, 0x28)),
            };
            row.SubItems[0].Text = p.Status == ParseStepStatus.Running ? mark + " 実行中" : mark + " " + FormatMs(p.ElapsedMs);
            row.SubItems[2].Text = p.Summary ?? "";
            row.ForeColor = color;
            row.EnsureVisible();
            if (p.Status == ParseStepStatus.Running)
            {
                SetPhase($"{p.Index + 1}/{p.Total} {p.StepName}");
                return;
            }
            _bar.Value = Math.Min(_bar.Maximum, p.Index + 1);
            if (p.Status is ParseStepStatus.Done or ParseStepStatus.Warning)
            {
                AddEntry(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Result, null, -1, null,
                    $"{mark} {p.StepName}" + (string.IsNullOrEmpty(p.Summary) ? "" : "：" + p.Summary) + $"（{FormatMs(p.ElapsedMs)}）") { Shapes = p.Shapes });
                if (p.Shapes != null)
                {
                    _stepShapes[p.StepName] = p.Shapes;
                    _replayQueue.Enqueue((p.StepName, p.Shapes));
                    if (_replay == null) StartNextReplay();
                }
            }
            else
            {
                AddEntry(AutoParseEvent.Info(AutoParsePhase.Trial, $"✗ {p.StepName} で失敗しました：{p.Summary}"));
            }
        }

        /// <summary>解析のメッセージ（JwFileHandle の SendMsg）を記録に足す。</summary>
        public void AddParseMessage(string message)
        {
            if (!_parseMode || string.IsNullOrWhiteSpace(message)) return;
            AddEntry(AutoParseEvent.Info(AutoParsePhase.Trial, message.Trim()));
        }

        /// <summary>本解析の完了（成功・失敗）。残りの再生を早送りにし、要確認の梁を記録に並べる。</summary>
        public void FinishParse(bool success, string message)
        {
            if (!_parseMode) return;
            _parseDone = true;
            _timer.Stop();
            _bar.Value = _bar.Maximum;
            _phase = _finalMessage = message;
            UpdateStatus();
            _backButton.Visible = success;
            var last = _stepShapes.Values.LastOrDefault();
            if (success && last != null) AddWarnings(last);
        }

        /// <summary>再生が終わるまで待つ（最大 max）。解析結果の画面へ切り替える前に、最後のステップまで見せる。</summary>
        public Task WaitReplayAsync(TimeSpan max)
        {
            if (_replay == null && _replayQueue.Count == 0) return Task.CompletedTask;
            _replayDone ??= new TaskCompletionSource();
            return Task.WhenAny(_replayDone.Task, Task.Delay(max));
        }

        private static string FormatMs(long ms) => ms < 1000 ? $"{ms} ms" : $"{ms / 1000.0:0.0} s";

        // ── 再生（ステップで識別した図形を 1 つずつ強調する） ──

        private sealed class Replay
        {
            public string Step = "";
            public RecognizedShapes Shapes = null!;
            public string? Category;
            public List<JwwPreviewControl.OverlayItem> Items = new();
            public int Shown;
            public Stopwatch Clock = Stopwatch.StartNew();
            public double DurationMs;
        }

        private readonly Queue<(string Step, RecognizedShapes Shapes)> _replayQueue = new();
        private Replay? _replay;
        private System.Windows.Forms.Timer? _replayTimer;
        private TaskCompletionSource? _replayDone;

        /// <summary>ステップ → 1 つずつ見せる図形の用途（null ＝ 再生しない。図形を更新するだけ）。</summary>
        private static string? ReplayCategory(string step) => step switch
        {
            "梁の識別" => ColorRoles.Beam,
            "柱の識別" => ColorRoles.Pillar,
            "切断位置の識別" => ColorRoles.Cutting,
            "切断梁の生成" => SplitCategory,
            "下階柱の識別" => ColorRoles.DownPillar,
            "連結の識別" => ColorRoles.Lianjie,
            "最終補正" => FinalCategory,
            _ => null,
        };

        private const string SplitCategory = "切断梁", FinalCategory = "梁番号";

        private void StartNextReplay()
        {
            while (_replayQueue.Count > 0)
            {
                var (step, shapes) = _replayQueue.Dequeue();
                _shapes = shapes;
                UpdateDimensions(shapes);
                var cat = ReplayCategory(step);
                var items = cat == null ? new List<JwwPreviewControl.OverlayItem>() : ReplayItems(shapes, cat);
                if (items.Count == 0)
                {
                    // 再生するものが無いステップ：図形だけ最新にする
                    _preview.SetReveal(null);
                    RefreshParseOverlay(force: true);
                    continue;
                }
                // 件数によらず 0.5～1.4 秒（解析が終わった後の残りは早送り）
                double dur = Math.Clamp(items.Count * 45.0, 500, _parseDone ? 700 : 1400);
                _replay = new Replay { Step = step, Shapes = shapes, Category = cat, Items = items, DurationMs = dur };
                SetPhase(_parseDone ? $"{_finalMessage}　（再生中：{step} {items.Count} 件）" : $"{step}：{items.Count} 件");
                // 再生中の用途は下の重ね図から外し、現れた分だけ見せる
                _preview.SetOverlay(BuildParseOverlay(shapes, cat, -1));
                _parseOverlayKey = default;
                _preview.SetReveal(items);
                _replayTimer ??= CreateReplayTimer();
                _replayTimer.Start();
                return;
            }
            // すべて再生した
            _replay = null;
            _replayTimer?.Stop();
            _preview.SetReveal(null);
            RefreshParseOverlay(force: true);
            if (_parseDone) SetPhase(_finalMessage);
            _replayDone?.TrySetResult();
            _replayDone = null;
        }

        private System.Windows.Forms.Timer CreateReplayTimer()
        {
            var t = new System.Windows.Forms.Timer { Interval = 30 };
            t.Tick += (s, e) => TickReplay();
            return t;
        }

        private void TickReplay()
        {
            var r = _replay;
            if (r == null) { _replayTimer?.Stop(); return; }
            // 次のステップが待っていれば少し早める（遅れをためない）
            double dur = r.DurationMs / (1 + _replayQueue.Count * 0.3);
            int target = (int)Math.Ceiling(r.Items.Count * Math.Min(1, r.Clock.Elapsed.TotalMilliseconds / dur));
            target = Math.Max(target, Math.Min(r.Items.Count, r.Shown + 1));
            _preview.RevealTo(target, r.Shown);
            r.Shown = target;
            if (target < r.Items.Count) return;
            // 最後の分を少し見せてから次へ
            if (r.Clock.Elapsed.TotalMilliseconds < dur + 150) return;
            _preview.RevealTo(r.Items.Count, r.Items.Count);
            StopReplay();
            StartNextReplay();
        }

        private void StopReplay()
        {
            _replay = null;
            _replayTimer?.Stop();
        }

        /// <summary>再生する図形（左上から右下へ順に）。</summary>
        private static List<JwwPreviewControl.OverlayItem> ReplayItems(RecognizedShapes s, string category)
        {
            var items = new List<(double Key1, double Key2, JwwPreviewControl.OverlayItem Item)>();
            void Add(double x, double y, JwwPreviewControl.OverlayItem it) => items.Add((-Math.Round(y, 3), x, it));
            switch (category)
            {
                case ColorRoles.Beam:
                    for (int i = 0; i < s.Beams.Count; i++) Add(s.Beams[i].X1, s.Beams[i].Y2, BeamItem(s, i, false, 1.5f));
                    break;
                case SplitCategory:
                    for (int i = 0; i < s.Beams.Count; i++)
                        if (i < s.BeamInfos.Count && s.BeamInfos[i].IsChild) Add(s.Beams[i].X1, s.Beams[i].Y2, BeamItem(s, i, false, 1.8f));
                    break;
                case FinalCategory:
                    for (int i = 0; i < s.Beams.Count; i++) Add(s.Beams[i].X1, s.Beams[i].Y2, BeamItem(s, i, true, 1.5f));
                    break;
                default:
                    foreach (var it in RoleItems(s, category, ColorOf(category), 1.5f)) Add(it.Points.Min(p => p.X), it.Points.Max(p => p.Y), it);
                    break;
            }
            return items.OrderBy(x => x.Key1).ThenBy(x => x.Key2).Select(x => x.Item).ToList();
        }

        static PointF P(CPoint p) => new((float)p.X, (float)p.Y);

        static PointF[] RectPts(ShapeRect r) => new[]
        {
            new PointF((float)r.X1, (float)r.Y1), new PointF((float)r.X2, (float)r.Y1),
            new PointF((float)r.X2, (float)r.Y2), new PointF((float)r.X1, (float)r.Y2),
        };

        /// <summary>梁 i の図形（要確認の梁は要確認の色。label なら梁番号を書く）。</summary>
        static JwwPreviewControl.OverlayItem BeamItem(RecognizedShapes s, int i, bool label, float width)
        {
            var info = i < s.BeamInfos.Count ? s.BeamInfos[i] : null;
            var c = info is { NeedsCheck: true } ? CheckColor : ColorOf(ColorRoles.Beam);
            return new JwwPreviewControl.OverlayItem(RectPts(s.Beams[i]), Color.FromArgb(220, c), true, true, info is { NeedsCheck: true } ? width + 0.8f : width)
            {
                Label = label && info != null && info.Code != "" ? info.Code : null,
            };
        }

        /// <summary>用途 role の図形（梁以外）。</summary>
        static IEnumerable<JwwPreviewControl.OverlayItem> RoleItems(RecognizedShapes s, string role, Color c, float w)
        {
            switch (role)
            {
                case ColorRoles.Pillar:
                    foreach (var r in s.Pillars) yield return new(RectPts(r), c, true, true, w);
                    break;
                case ColorRoles.Cutting:
                    foreach (var t in s.Cuttings) yield return new(t.Select(P).ToArray(), c, true, true, w);
                    break;
                case ColorRoles.DownPillar:
                    // × は 2 本の線で 1 つ
                    for (int i = 0; i + 1 < s.DownPillars.Count; i += 2)
                        yield return new(new[] { P(s.DownPillars[i].A), P(s.DownPillars[i].B), P(s.DownPillars[i + 1].A), P(s.DownPillars[i + 1].B) }, c, false, false, w + 0.4f);
                    break;
                case ColorRoles.Lianjie:
                    foreach (var (a, b) in s.Lianjie) yield return new(new[] { P(a), P(b) }, c, false, false, w);
                    break;
            }
        }

        /// <summary>
        /// 本解析の重ね図：梁（梁番号つき・要確認の梁は要確認の色）・柱・切断・下階柱・連結。
        /// exclude の用途は外す（再生中の用途）。切断梁の生成の再生中は、切断された元の梁を淡く示す。
        /// </summary>
        private static List<JwwPreviewControl.OverlayItem> BuildParseOverlay(RecognizedShapes s, string? exclude, int hovered)
        {
            var items = new List<JwwPreviewControl.OverlayItem>();
            if (exclude == SplitCategory)
            {
                foreach (var r in s.ParentBeams) items.Add(new(RectPts(r), Color.FromArgb(170, ColorOf(ColorRoles.Cutting)), true, true, 1.2f));
                for (int i = 0; i < s.Beams.Count; i++)
                    if (!(i < s.BeamInfos.Count && s.BeamInfos[i].IsChild)) items.Add(BeamItem(s, i, false, 1.3f));
            }
            else if (exclude != ColorRoles.Beam)
            {
                // 最終補正の再生中は、梁を淡く下に残す（梁番号つきで 1 本ずつ濃くなる）
                bool faint = exclude == FinalCategory;
                for (int i = 0; i < s.Beams.Count; i++)
                {
                    var it = BeamItem(s, i, !faint, 1.3f);
                    items.Add(faint ? it with { Color = Color.FromArgb(70, it.Color), Width = 1f } : it);
                }
            }
            foreach (var role in new[] { ColorRoles.Pillar, ColorRoles.Cutting, ColorRoles.DownPillar, ColorRoles.Lianjie })
                if (role != exclude) items.AddRange(RoleItems(s, role, Color.FromArgb(210, ColorOf(role)), 1.3f));
            return items;
        }

        /// <summary>再生していないときの重ね図（最新、または手順の表・記録で選んだステップの図形）。</summary>
        private void RefreshParseOverlay(bool force = false)
        {
            if (_replay != null && !force) return;
            var shapes = _hoverEntry?.Beams == null ? _hoverEntry?.Shapes ?? _userStepShapes ?? _shapes : _shapes;
            bool show = _showShapes.Checked && shapes != null;
            var key = (shapes, show, 0);
            if (!force && _parseOverlayKey == key) return;
            _parseOverlayKey = key;
            _preview.SetOverlay(show ? BuildParseOverlay(shapes!, null, -1) : null);
            UpdateDimensions(shapes);
        }

        private void ClickStep(ListViewItem? item)
        {
            if (item == null || _replay != null) return;
            var step = (string)item.Tag;
            var shapes = _stepShapes.GetValueOrDefault(step);
            if (shapes == null || ReferenceEquals(shapes, _userStepShapes)) { _userStepShapes = null; item.Selected = false; }
            else _userStepShapes = shapes;
            RefreshParseOverlay();
        }

        // ── 要確認の梁（記録の行 → 縮図） ──

        private void AddWarnings(RecognizedShapes s)
        {
            if (s.Warnings.Count == 0)
            {
                AddEntry(AutoParseEvent.Info(AutoParsePhase.Trial, $"要確認の梁はありません（梁 {s.Beams.Count} 本）"));
                return;
            }
            foreach (var w in s.Warnings)
            {
                AddEntry(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Info, ColorRoles.Beam, -1, null,
                    $"【{w.Kind}】{w.Message}　※行を指すと縮図に表示、押すとその梁へ移動") { Shapes = s, Beams = w.Beams });
                // 梁ごとの行（多すぎる場合は先頭だけ）
                foreach (var i in w.Beams.Take(30))
                {
                    var info = i < s.BeamInfos.Count ? s.BeamInfos[i] : null;
                    string code = info == null || info.Code == "" ? "（梁番号なし）" : info.Code;
                    string detail = info is { DroppedGExtra: true } && w.Message.StartsWith("G") ? $"　削除した位置 {info.DroppedAt}mm" : "";
                    AddEntry(new AutoParseEvent(AutoParsePhase.Trial, AutoParseState.Result, ColorRoles.Beam, -1, null,
                        $"　{code}　長さ {info?.LengthMm:0}mm{detail}") { Shapes = s, Beams = new[] { i } });
                }
                if (w.Beams.Length > 30)
                    AddEntry(AutoParseEvent.Info(AutoParsePhase.Trial, $"　ほか {w.Beams.Length - 30} 本"));
            }
        }

        private void HoverLogParse(AutoParseEvent? e)
        {
            if (ReferenceEquals(e, _hoverEntry)) return;
            _hoverEntry = e;
            _log.Invalidate();
            if (e?.Beams is { } beams && e.Shapes != null)
                _preview.SetFocus(beams.Where(i => i < e.Shapes.Beams.Count).Select(i => FocusItem(e.Shapes, i)).ToList());
            else if (_hoverBeam < 0)
                _preview.SetFocus(null);
            RefreshParseOverlay();
        }

        private void ClickLog(int index)
        {
            var e = index >= 0 && index < _entries.Count ? _entries[index] : null;
            if (e?.Beams is not { Length: > 0 } beams || e.Shapes == null) return;
            var rects = beams.Where(i => i < e.Shapes.Beams.Count).Select(i => e.Shapes.Beams[i]).ToList();
            if (rects.Count == 0) return;
            var r = RectangleF.FromLTRB((float)rects.Min(b => b.X1), (float)rects.Min(b => b.Y1), (float)rects.Max(b => b.X2), (float)rects.Max(b => b.Y2));
            // 1 本だけなら周りも見えるように広げる
            float pad = Math.Max(r.Width, r.Height) * (rects.Count == 1 ? 1.5f : 0.15f);
            r.Inflate(pad, pad);
            _preview.FitTo(r, onlyIfUntouched: false);
        }

        static JwwPreviewControl.OverlayItem FocusItem(RecognizedShapes s, int i)
        {
            var info = i < s.BeamInfos.Count ? s.BeamInfos[i] : null;
            var c = info is { NeedsCheck: true } ? CheckColor : Color.FromArgb(20, 20, 20);
            return new JwwPreviewControl.OverlayItem(RectPts(s.Beams[i]), c, true, true, 3f) { Label = info?.Code is { Length: > 0 } code ? code : null };
        }

        /// <summary>寸法（「寸法」がオンで、表示している図形に寸法があるとき）。図の範囲は梁と柱の外形。</summary>
        private void UpdateDimensions(RecognizedShapes? s)
        {
            if (!_showDims.Checked || s is not { Dimensions.Count: > 0, Beams.Count: > 0 })
            {
                _preview.SetDimensions(null, RectangleF.Empty);
                return;
            }
            var rects = s.Beams.Concat(s.Pillars);
            var fig = RectangleF.FromLTRB((float)rects.Min(r => r.X1), (float)rects.Min(r => r.Y1), (float)rects.Max(r => r.X2), (float)rects.Max(r => r.Y2));
            _preview.SetDimensions(s.Dimensions, fig);
        }

        // ── 縮図の梁を指す ──

        private Point _tipAt;

        private void HoverPreview(PointF? world)
        {
            var s = _userStepShapes ?? _shapes;
            int hit = -1;
            if (world is { } w && s is { BeamInfos.Count: > 0 } && s.BeamInfos.Count == s.Beams.Count && _replay == null)
            {
                double tol = _preview.WorldPerPixel * 3;
                double best = double.MaxValue;
                for (int i = 0; i < s.Beams.Count; i++)
                {
                    var r = s.Beams[i];
                    if (!r.Contains(w.X, w.Y, tol)) continue;
                    if (r.Area < best) { best = r.Area; hit = i; }
                }
            }
            if (hit == _hoverBeam) return;
            _hoverBeam = hit;
            if (hit < 0)
            {
                _beamTip.Hide(_preview);
                _preview.SetHotDimension(null);
                if (_hoverEntry?.Beams == null) _preview.SetFocus(null);
                return;
            }
            _preview.SetFocus(new[] { FocusItem(s!, hit) });
            if (hit < s!.BeamSpans.Count) _preview.SetHotDimension((s.BeamInfos[hit].Horizontal, s.BeamSpans[hit].Start, s.BeamSpans[hit].End));
            var info = s!.BeamInfos[hit];
            var lines = new List<string>
            {
                $"梁 {(info.Code == "" ? "（梁番号なし）" : info.Code)}{(info.IsChild ? "（切断梁）" : "")}",
                $"長さ {info.LengthMm:0}mm・幅 {info.WidthMm}mm・{(info.Horizontal ? "横" : "縦")}",
                $"端部 {info.Start} → {info.End}",
            };
            if (info.DroppedGExtra) lines.Add($"【要確認】G 端の追加穴を削除（{info.DroppedAt}mm）");
            if (info.LianjieBlocked) lines.Add("【要確認】連結穴を柱の先へ移せない（梁の範囲外）");
            if (info.MissingEndHole) lines.Add("【注意】終端穴が見つからない");
            var pt = _preview.PointToClient(Cursor.Position);
            _tipAt = new Point(pt.X + 16, pt.Y + 16);
            _beamTip.Show(string.Join("\n", lines), _preview, _tipAt);
        }
    }
}
