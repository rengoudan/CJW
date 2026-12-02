using System.Diagnostics;
using System.Drawing;
using JwShapeCommon.ColorInference;
using RGBControls.Classes;

namespace RGBControls.Controls
{
    /// <summary>
    /// 2026年12月1日 自動解析（推定・試行解析）の過程の表示。解析画面で設定が決まるまでの待ち時間に表示する。
    ///   左　：図面の縮図。全体を灰色で描き、採用した用途の色を用途の表示色で、今試している色を太く強調する
    ///   右上：用途ごとの状態（推定 → 試行 → 採用）。行を選ぶとその用途の色だけを強調する（もう一度押すと解除）
    ///   右下：過程の記録。行にカーソルを置くとその行の色を強調する
    ///   下　：ファイル名・段階・経過時間
    /// 進捗は AutoParseEvent（UI スレッドで Apply を呼ぶこと。Progress&lt;T&gt; を UI スレッドで作れば自動で戻る）。
    /// </summary>
    public sealed partial class AutoParseLiveView : UserControl
    {
        /// <summary>用途の表示色（縮図の強調と、状態の色見本）。</summary>
        public static readonly IReadOnlyDictionary<string, Color> RoleColors = new Dictionary<string, Color>
        {
            [ColorRoles.Beam] = Color.FromArgb(30, 100, 220),
            [ColorRoles.Pillar] = Color.FromArgb(20, 150, 60),
            [ColorRoles.Cutting] = Color.FromArgb(235, 120, 0),
            [ColorRoles.DownPillar] = Color.FromArgb(140, 60, 190),
            [ColorRoles.Lianjie] = Color.FromArgb(220, 30, 40),
            [ColorRoles.PillarText] = Color.FromArgb(0, 150, 160),
        };

        static readonly string[] RoleOrder =
            { ColorRoles.Beam, ColorRoles.Pillar, ColorRoles.Cutting, ColorRoles.DownPillar, ColorRoles.Lianjie, ColorRoles.PillarText };

        static Color ColorOf(string? role) => role != null && RoleColors.TryGetValue(role, out var c) ? c : Color.Red;

        private readonly JwwPreviewControl _preview;
        private readonly ListView _roles;
        private readonly ListBox _log;
        private readonly Label _status;
        private readonly ProgressBar _bar;
        private readonly System.Windows.Forms.Timer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly string _fileName;
        private string _phase = "図面を読み込んでいます";

        /// <summary>用途 → 今の色（-1 ＝ なし）。</summary>
        private readonly Dictionary<string, int> _roleColor = new();
        /// <summary>過程の記録の各行（強調する色のため）。</summary>
        private readonly List<AutoParseEvent> _entries = new();

        /// <summary>試行中の候補（解析が進むと変わる）と、利用者が選んだ・指した色（こちらを優先）。</summary>
        private (int Color, Color Display)? _liveActive, _userActive, _hoverActive;

        // ── 2026年12月1日 識別した図形（第二期）：色の強調だけでは同じ色のどの線が梁になったか分からないので、
        //    試行の解析結果（梁の矩形・柱・切断の三角形・下階柱の ×・連結）を用途の表示色で重ねる ──

        /// <summary>今表示している識別結果（推定の梁 → 試行の結果 → 採用した試行の結果 と更新）。</summary>
        private RecognizedShapes? _shapes;
        /// <summary>試行の結果（用途・色・描き方ごと）。採用が決まったら、その試行の図形に切り替える。</summary>
        private readonly Dictionary<(string Role, int Color, string? Method), RecognizedShapes> _resultShapes = new();
        /// <summary>強調する用途：試行中の用途 / 表で選んだ用途 / 記録で指した行の用途（後ほど優先）。</summary>
        private string? _liveRole, _userRole, _hoverRole;
        /// <summary>記録で指した試行結果の行の図形（その試行で何が識別されたかを見る）。</summary>
        private RecognizedShapes? _hoverShapes;
        private readonly CheckBox _showShapes;
        private readonly CheckBox _showDims;
        private (RecognizedShapes? Shapes, string? Role, bool Show) _overlayKey;

        public AutoParseLiveView(string fileName)
        {
            _fileName = fileName;
            BackColor = Color.White;

            _preview = new JwwPreviewControl { Dock = DockStyle.Fill, EmptyText = "図面を読み込んでいます…" };

            _roles = new ListView
            {
                Dock = DockStyle.Top,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                OwnerDraw = true,
                Height = 30 + 26 * RoleOrder.Length,
            };
            _roles.Columns.Add("項目", 118);
            _roles.Columns.Add("色", 110);
            _roles.Columns.Add("状態", 170);
            foreach (var r in RoleOrder)
            {
                var item = new ListViewItem(new[] { r, "—", "待機" }) { Tag = r };
                _roles.Items.Add(item);
                _roleColor[r] = -1;
            }
            _roles.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            _roles.DrawSubItem += DrawRoleCell;
            _roles.MouseClick += (s, e) => ToggleRole(_roles.GetItemAt(e.X, e.Y));

            // 長い行は折り返して表示する（行ごとに高さを測る）
            _log = new ListBox
            {
                Dock = DockStyle.Fill,
                IntegralHeight = false,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawVariable,
            };
            _log.MeasureItem += MeasureLog;
            _log.DrawItem += DrawLog;
            _log.Resize += (s, e) => RemeasureLog();
            _log.MouseMove += (s, e) => HoverLog(_log.IndexFromPoint(e.Location));
            _log.MouseLeave += (s, e) => HoverLog(-1);
            _log.MouseClick += (s, e) => ClickLog(_log.IndexFromPoint(e.Location));
            _preview.WorldMouseMove += (s, p) => HoverPreview(p);

            var logTitle = new Label { Dock = DockStyle.Top, Height = 30, Text = "解析の過程", TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(2, 0, 0, 4) };
            var right = new Panel { Dock = DockStyle.Right, Width = 440, Padding = new Padding(8, 0, 0, 0) };
            var logBox = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };
            logBox.Controls.Add(_log);
            right.Controls.Add(logBox);
            right.Controls.Add(logTitle);
            right.Controls.Add(_roles);
            _steps = CreateStepList();
            right.Controls.Add(_steps);

            _status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
            _bar = new ProgressBar { Dock = DockStyle.Right, Width = 160, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30 };
            // 2026年12月3日 高さは表示スケールに合わせる（150% だと「解析結果を表示」ボタンが窮屈だった）
            int px(float v) => (int)Math.Round(v * DeviceDpi / 96f);
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = px(40), Padding = new Padding(0, px(6), 0, px(4)) };
            bottom.Controls.Add(_status);
            bottom.Controls.Add(_bar);
            _backButton = new Button { Text = "解析結果を表示", Dock = DockStyle.Right, AutoSize = true, Visible = false, FlatStyle = FlatStyle.System };
            _backButton.Click += (s, e) => BackRequested?.Invoke(this, EventArgs.Empty);
            bottom.Controls.Add(_backButton);

            _showShapes = new CheckBox
            {
                Text = "識別した図形を重ねる",
                Checked = true,
                AutoSize = true,
                Dock = DockStyle.Left,
            };
            _showShapes.CheckedChanged += (s, e) => RefreshOverlay();
            var hint = new Label
            {
                Text = "ホイール 拡大縮小・ドラッグ 移動・ダブルクリック 全体",
                Dock = DockStyle.Right,
                AutoSize = true,
                ForeColor = Color.Gray,
                TextAlign = ContentAlignment.MiddleRight,
            };
            var previewBar = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(0, 0, 0, 4) };
            _showDims = new CheckBox { Text = "寸法", Checked = true, AutoSize = true, Dock = DockStyle.Left, Padding = new Padding(12, 0, 0, 0) };
            _showDims.CheckedChanged += (s, e) => UpdateDimensions(_userStepShapes ?? _shapes);
            previewBar.Controls.Add(_showDims);
            previewBar.Controls.Add(_showShapes);
            previewBar.Controls.Add(hint);
            var previewBox = new Panel { Dock = DockStyle.Fill };
            previewBox.Controls.Add(_preview);
            previewBox.Controls.Add(previewBar);

            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8) };
            body.Controls.Add(previewBox);
            body.Controls.Add(right);
            body.Controls.Add(bottom);
            Controls.Add(body);

            _timer = new System.Windows.Forms.Timer { Interval = 200 };
            _timer.Tick += (s, e) => UpdateStatus();
            _timer.Start();
            UpdateStatus();
        }

        /// <summary>用途の表は全行が見える高さにする（行の高さはフォントで決まるので、作った後に測る）。</summary>
        private void FitRoles()
        {
            if (!_roles.IsHandleCreated || _roles.Items.Count == 0) return;
            var first = _roles.GetItemRect(0);
            int header = first.Top > 0 ? first.Top : _roles.Font.Height + 10;
            _roles.Height = header + first.Height * _roles.Items.Count + 6;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke(FitRoles);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (IsHandleCreated) BeginInvoke(FitRoles);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Stop();
                _timer.Dispose();
                _replayTimer?.Dispose();
                _beamTip.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>段階の表示（「候補の設定で試しに解析しています」など）。</summary>
        public void SetPhase(string phase)
        {
            _phase = phase;
            UpdateStatus();
        }

        /// <summary>過程の記録に 1 行足す（用途に関係しない説明）。</summary>
        public void AddLog(string message) => AddEntry(AutoParseEvent.Info(AutoParsePhase.Infer, message));

        /// <summary>進捗を 1 件反映する（UI スレッドで呼ぶ）。</summary>
        public void Apply(AutoParseEvent e)
        {
            if (IsDisposed) return;
            if (e.Drawing != null)
            {
                _preview.SetStats(JwwColorStats.FromInference(e.Drawing));
                SetPhase("図面から解析設定を推定しています");
                SetRoleState(RoleOrder[0], "推定中…");
            }

            switch (e.State)
            {
                case AutoParseState.Trying when e.Role != null:
                    if (e.Phase == AutoParsePhase.Trial) SetPhase("候補の設定で試しに解析しています");
                    _liveActive = e.Color >= 0 ? (e.Color, ColorOf(e.Role)) : null;
                    _liveRole = e.Role;
                    SetRoleState(e.Role, $"試行中 {ColorLabel(e.Color, e.Method)}");
                    ApplyActive();
                    RefreshOverlay();
                    break;
                case AutoParseState.Result when e.Role != null && e.Shapes != null:
                    // 試行の結果：その設定で識別できた図形に切り替える（試行中の用途を強調）
                    _resultShapes[(e.Role, e.Color, e.Method)] = e.Shapes;
                    _shapes = e.Shapes;
                    SetRoleState(e.Role, $"試行中 {ColorLabel(e.Color, e.Method)} → {e.Shapes.CountOf(e.Role)}");
                    RefreshOverlay();
                    break;
                case AutoParseState.Adopted when e.Role != null:
                case AutoParseState.NotFound when e.Role != null:
                    {
                        bool found = e.State == AutoParseState.Adopted;
                        if (_roleColor.ContainsKey(e.Role)) _roleColor[e.Role] = found ? e.Color : -1;
                        SetRoleColor(e.Role, found ? ColorLabel(e.Color, e.Method) : "—");
                        SetRoleState(e.Role, (e.Phase == AutoParsePhase.Infer ? "推定" : "採用") + (found ? " ✔" : "：なし"));
                        if (e.Phase == AutoParsePhase.Infer)
                        {
                            // 推定は用途の順に進む：次の用途を「推定中」にする
                            int i = Array.IndexOf(RoleOrder, e.Role);
                            if (i >= 0 && i + 1 < RoleOrder.Length) SetRoleState(RoleOrder[i + 1], "推定中…");
                            // 推定の梁：梁幅の矩形
                            if (e.Shapes != null) _shapes = e.Shapes;
                        }
                        else
                        {
                            _liveActive = null;
                            _liveRole = null;
                            // 採用した候補を試したときの図形にする（試していなければ今の図形のまま）
                            if (_resultShapes.TryGetValue((e.Role, e.Color, e.Method), out var adopted)) _shapes = adopted;
                            if (found && _shapes != null) SetRoleState(e.Role, $"採用 ✔（{_shapes.CountOf(e.Role)}）");
                        }
                        RebuildLayers();
                        ApplyActive();
                        RefreshOverlay();
                        break;
                    }
            }
            AddEntry(e);
        }

        /// <summary>完了：経過時間の表示を止める。</summary>
        public void Finish(string message)
        {
            _liveActive = null;
            _liveRole = null;
            ApplyActive();
            RefreshOverlay();
            _timer.Stop();
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Value = _bar.Maximum;
            _phase = message;
            UpdateStatus();
        }

        // ── 内部 ──

        private void UpdateStatus() =>
            _status.Text = $"{_fileName}　{_phase}{(_timer.Enabled ? "…" : "")}　{_clock.Elapsed.TotalSeconds:0.0} 秒";

        private static string ColorLabel(int color, string? method) =>
            color < 0 ? "—" : $"lc{color}" + (method == null ? "" : method == "Line" ? "/線" : "/ソリッド");

        private ListViewItem? RowOf(string role) => _roles.Items.Cast<ListViewItem>().FirstOrDefault(i => (string)i.Tag == role);

        private void SetRoleState(string role, string state)
        {
            if (RowOf(role) is { } row && row.SubItems[2].Text != state) row.SubItems[2].Text = state;
        }

        private void SetRoleColor(string role, string text)
        {
            if (RowOf(role) is { } row) row.SubItems[1].Text = text;
        }

        /// <summary>採用済み（推定・試行）の用途の色をレイヤーにする。同じ色を複数の用途が使うときは後の用途の表示色。</summary>
        private void RebuildLayers()
        {
            _preview.ClearLayers();
            foreach (var r in RoleOrder)
                if (_roleColor.TryGetValue(r, out var c) && c >= 0) _preview.SetLayer(c, ColorOf(r));
        }

        private void ApplyActive()
        {
            var a = _hoverActive ?? _userActive ?? _liveActive;
            if (a is { } v) _preview.SetActive(v.Color, v.Display);
            else _preview.ClearActive();
        }

        private void ToggleRole(ListViewItem? item)
        {
            if (item == null) return;
            var role = (string)item.Tag;
            int c = _roleColor.GetValueOrDefault(role, -1);
            var next = c >= 0 ? (c, ColorOf(role)) : ((int, Color)?)null;
            if (_userRole == role) { _userActive = null; _userRole = null; item.Selected = false; }
            else { _userActive = next; _userRole = role; }
            ApplyActive();
            RefreshOverlay();
        }

        private void HoverLog(int index)
        {
            var e = index >= 0 && index < _entries.Count ? _entries[index] : null;
            if (_parseMode) { HoverLogParse(e); return; }
            var next = e is { Color: >= 0 } ? (e.Color, ColorOf(e.Role)) : ((int, Color)?)null;
            var shapes = e?.Shapes;
            if (next == _hoverActive && ReferenceEquals(shapes, _hoverShapes)) return;
            _hoverActive = next;
            _hoverShapes = shapes;
            _hoverRole = e?.Role;
            _log.Invalidate();
            ApplyActive();
            RefreshOverlay();
        }

        /// <summary>識別した図形を、用途の表示色で縮図に重ねる。強調する用途があればそれ以外は淡く。</summary>
        private bool _fittedToBeams;

        private void RefreshOverlay()
        {
            // 梁が分かったら、表示範囲を梁の範囲に寄せる（1 回だけ。利用者が動かした後は動かさない）
            if (!_fittedToBeams && _shapes is { Beams.Count: > 0 } bs)
            {
                _fittedToBeams = true;
                var r = RectangleF.FromLTRB((float)bs.Beams.Min(b => b.X1), (float)bs.Beams.Min(b => b.Y1),
                                            (float)bs.Beams.Max(b => b.X2), (float)bs.Beams.Max(b => b.Y2));
                _preview.FitTo(r);
            }
            if (_parseMode) { RefreshParseOverlay(); return; }
            var shapes = _hoverShapes ?? _shapes;
            var role = _hoverRole ?? _userRole ?? _liveRole;
            bool show = _showShapes.Checked && shapes != null;
            if (_overlayKey == (shapes, role, show)) return;
            _overlayKey = (shapes, role, show);
            _preview.SetOverlay(show ? BuildOverlay(shapes!, role) : null);
        }

        private static List<JwwPreviewControl.OverlayItem> BuildOverlay(RecognizedShapes s, string? emphasis)
        {
            var items = new List<JwwPreviewControl.OverlayItem>();
            static PointF P(CPoint p) => new((float)p.X, (float)p.Y);
            static PointF[] Rect(ShapeRect r) => new[]
            {
                new PointF((float)r.X1, (float)r.Y1), new PointF((float)r.X2, (float)r.Y1),
                new PointF((float)r.X2, (float)r.Y2), new PointF((float)r.X1, (float)r.Y2),
            };
            // 強調する用途は太く濃く、それ以外は細く淡く。強調が無ければ全部ふつうに
            (Color Color, float Width) Style(string role)
            {
                var c = ColorOf(role);
                if (emphasis == null) return (Color.FromArgb(220, c), 1.5f);
                return role == emphasis ? (c, 2.4f) : (Color.FromArgb(70, c), 1f);
            }
            // 強調する用途を最後に描く（上に重なる）
            foreach (var role in RoleOrder.OrderBy(r => r == emphasis ? 1 : 0))
            {
                var (c, w) = Style(role);
                switch (role)
                {
                    case ColorRoles.Beam:
                        foreach (var r in s.Beams) items.Add(new(Rect(r), c, true, true, w));
                        break;
                    case ColorRoles.Pillar:
                        foreach (var r in s.Pillars) items.Add(new(Rect(r), c, true, true, w));
                        break;
                    case ColorRoles.Cutting:
                        foreach (var t in s.Cuttings) items.Add(new(t.Select(P).ToArray(), c, true, true, w));
                        break;
                    case ColorRoles.DownPillar:
                        foreach (var (a, b) in s.DownPillars) items.Add(new(new[] { P(a), P(b) }, c, false, false, w + 0.4f));
                        break;
                    case ColorRoles.Lianjie:
                        foreach (var (a, b) in s.Lianjie) items.Add(new(new[] { P(a), P(b) }, c, false, false, w));
                        break;
                }
            }
            return items;
        }

        private void AddEntry(AutoParseEvent e)
        {
            if (string.IsNullOrEmpty(e.Message)) return;
            // 末尾を見ているときだけ自動で送る（遡って読んでいる間は動かさない）
            int n = _log.Items.Count;
            bool follow = n == 0 || _log.GetItemRectangle(n - 1).Bottom <= _log.ClientSize.Height + 2;
            _entries.Add(e);
            _log.Items.Add(e.Message);
            if (follow) _log.TopIndex = _log.Items.Count - 1;
        }

        // ── 過程の記録（折り返し表示） ──

        private const int LogPad = 3;
        private const TextFormatFlags LogFlags = TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.NoPrefix;

        /// <summary>試行の結果行（「→」で始まる）と説明行は字下げして色を変える。</summary>
        private static bool IsSubLine(AutoParseEvent e) => e.State == AutoParseState.Result;

        private int LogTextWidth(AutoParseEvent e) => Math.Max(40, _log.ClientSize.Width - 2 * LogPad - (IsSubLine(e) ? 14 : 0) - 6);

        private void MeasureLog(object? sender, MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _entries.Count) return;
            var entry = _entries[e.Index];
            var size = TextRenderer.MeasureText(entry.Message.TrimStart(), _log.Font, new Size(LogTextWidth(entry), int.MaxValue), LogFlags);
            e.ItemHeight = Math.Min(255, size.Height + 2 * LogPad);
        }

        private void DrawLog(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _entries.Count) return;
            var entry = _entries[e.Index];
            bool linked = entry.Beams is { Length: > 0 };
            bool hover = (_hoverActive != null || _hoverEntry != null) && _log.IndexFromPoint(_log.PointToClient(Cursor.Position)) == e.Index;
            using (var bg = new SolidBrush(hover ? Color.FromArgb(240, 244, 252) : linked ? Color.FromArgb(255, 246, 250) : _log.BackColor))
                e.Graphics.FillRectangle(bg, e.Bounds);
            int indent = IsSubLine(entry) || entry.State == AutoParseState.Result ? 14 : 0;
            if (linked || entry.Role != null && entry.Color >= 0 && entry.State != AutoParseState.Result)
            {
                // 用途の色の印（その行の色を縮図で強調できることを示す）。要確認の梁を指す行は要確認の色
                using var b = new SolidBrush(linked ? CheckColor : ColorOf(entry.Role));
                e.Graphics.FillRectangle(b, e.Bounds.X + 1, e.Bounds.Y + LogPad + 2, 3, Math.Max(6, e.Bounds.Height - 2 * LogPad - 4));
            }
            var fore = linked ? Color.FromArgb(150, 0, 80) : entry.State switch
            {
                AutoParseState.Result => Color.FromArgb(90, 90, 90),
                AutoParseState.NotFound => Color.Gray,
                AutoParseState.Adopted => Color.Black,
                AutoParseState.Trying => ColorOf(entry.Role),
                _ => Color.FromArgb(40, 40, 40),
            };
            var rect = new Rectangle(e.Bounds.X + LogPad + 6 + indent, e.Bounds.Y + LogPad, LogTextWidth(entry), e.Bounds.Height - 2 * LogPad);
            TextRenderer.DrawText(e.Graphics, entry.Message.TrimStart(), _log.Font, rect, fore, LogFlags);
        }

        /// <summary>幅が変わったら行の高さを測り直す（OwnerDrawVariable の高さは追加時にしか測られない）。</summary>
        private int _measuredWidth = -1;
        private void RemeasureLog()
        {
            if (_log.ClientSize.Width == _measuredWidth || _log.Items.Count == 0) { _measuredWidth = _log.ClientSize.Width; return; }
            _measuredWidth = _log.ClientSize.Width;
            int top = _log.TopIndex;
            var items = _log.Items.Cast<object>().ToArray();
            _log.BeginUpdate();
            _log.Items.Clear();
            _log.Items.AddRange(items);
            _log.TopIndex = Math.Min(top, _log.Items.Count - 1);
            _log.EndUpdate();
        }

        private void DrawRoleCell(object? sender, DrawListViewSubItemEventArgs e)
        {
            if (e.Item == null || e.SubItem == null) return;
            var role = (string)e.Item.Tag;
            bool selected = e.Item.Selected;
            using (var bg = new SolidBrush(selected ? Color.FromArgb(225, 235, 250) : Color.White))
                e.Graphics.FillRectangle(bg, e.Bounds);
            var rect = e.Bounds;
            if (e.ColumnIndex == 0)
            {
                // 用途の色見本
                var chip = new Rectangle(rect.X + 6, rect.Y + (rect.Height - 12) / 2, 12, 12);
                using var b = new SolidBrush(ColorOf(role));
                e.Graphics.FillRectangle(b, chip);
                rect = Rectangle.FromLTRB(chip.Right + 6, rect.Top, rect.Right, rect.Bottom);
            }
            var state = e.Item.SubItems[2].Text;
            var fore = e.ColumnIndex == 2 && state.StartsWith("試行中") ? ColorOf(role)
                     : e.ColumnIndex == 2 && state.Contains("なし") ? Color.Gray
                     : Color.Black;
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, _roles.Font, rect, fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }
}
