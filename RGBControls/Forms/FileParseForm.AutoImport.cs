using JwCore;
using JwServices;
using JwShapeCommon;
using JwShapeCommon.ColorInference;
using RGBControls.Classes;

namespace RGBJWMain.Forms
{
    /// <summary>
    /// 2026年11月29日 図面を開いたらすぐ解析する流れ（FloorImportFlow から AutoImport を指定して開く）。
    ///   1) 図面から色を推定し、開始設定を決める（AutoParseSettings：顧客設定はこの図面に根拠がある項目だけ使い、他は推定値）
    ///   2) 試行解析（ParseTrials）：項目ごとに顧客設定・推定・他の候補・別の描き方で実際に解析し、結果が最も良い設定を採用。
    ///      解析設定画面を見せずに確定して解析（顧客設定はまだ保存しない）
    ///   3) 上部に使った設定を 1 行で表示。「試行結果」で候補ごとの解析結果の図を見比べ、別の候補で解析し直せる。
    ///      それでも違っていれば「再解析」で設定を変える
    ///   4) 階名はツールバーで直せる。「保存」で解析結果と、使った解析設定（顧客設定）を保存
    ///      （2026年12月1日 材料＝梁の型番は解析では選ばない。幅 100/200 だけ記録し、予算作成時に選ぶ）
    /// AutoImport が null のときは従来どおり（呼び出し側で解析設定を確定済み）。
    /// </summary>
    public partial class FileParseForm
    {
        public sealed record AutoImportOptions(JwCustDesignConstData? SavedSettings);

        public AutoImportOptions? AutoImport { get; set; }

        /// <summary>今回の解析に使った設定。解析結果を保存するときに顧客設定として保存する。</summary>
        private JwCustDesignConstData? _pendingSettings;
        private JwwColorInference? _inference;
        /// <summary>試行解析の結果（「試行結果」で予覧する）。試行していなければ null。</summary>
        private ParseTrials? _trials;
        private Button? _trialsButton;
        private List<AutoParseSettings.Row>? _usedSettings;
        /// <summary>開始設定で顧客設定を図面に合わせて差し替えた理由。</summary>
        private readonly List<string> _startNotes = new();
        private Panel? _settingsStrip;
        private Label? _settingsLabel;
        private TextBox? _floorBox;
        private readonly ToolTip _autoTip = new();

        /// <summary>推定 → 設定の確定（画面は見せない）。中止・失敗なら false（窓を閉じる）。</summary>
        private async Task<bool> PrepareAutoImportAsync()
        {
            var opt = AutoImport!;
            _parsing = true; // 推定中も閉じられないようにする（解析中と同じ扱い）
            uiSymbolButton1.Enabled = false;
            // 2026年12月1日 待ち時間に、図面の縮図の上で推定・試行の過程を強調しながら表示する（AutoParseLiveView）
            var waiting = new RGBControls.Controls.AutoParseLiveView(Path.GetFileName(_path))
            {
                Dock = DockStyle.Fill,
                Font = new Font((SystemFonts.MessageBoxFont ?? Font).FontFamily, 10.5f),
            };
            uiSplitContainer1.Panel2.Controls.Add(waiting);
            waiting.BringToFront();
            // UI スレッドで作るので、推定・試行のスレッドからの通知は UI スレッドで Apply される
            var events = new Progress<AutoParseEvent>(e => { if (!waiting.IsDisposed) waiting.Apply(e); });
            bool decided = false;
            try
            {
                try
                {
                    _inference = await Task.Run(() => JwwColorInference.Infer(_path, events));
                    foreach (var r in _inference.Roles)
                        JwLogging.AppLog.Info("自動解析：色の推定 {Role} = lc{Color} {Method} 確信度 {Confidence:0.00} {Evidence}", r.Name, r.Color, r.Method, r.Confidence, r.Evidence);
                }
                catch (Exception ex)
                {
                    // 推定できなくても、保存済みの設定があればそれで解析できる
                    JwLogging.AppLog.Warn(ex, "自動解析：色の推定に失敗 {File}", Path.GetFileName(_path));
                    uiTextBox1.AppendText("色の推定に失敗しました。保存済みの解析設定で解析します。" + Environment.NewLine);
                    waiting.AddLog($"色の推定に失敗しました（{ex.Message}）。保存済みの解析設定で解析します");
                }
                if (IsDisposed) return false;

                // 画法の記憶：この図面に似た画法（過去に保存した図面）があれば、その設定を開始の基準にする
                FindStyleMatch();

                // 開始設定（画法の記憶 → 顧客設定 → 推定）を確定し、他の項目（線種・継手の近接距離・K柱の種類など）も JwFileConsts に反映
                _startNotes.Clear();
                var plan = AutoParseSettings.Plan(opt.SavedSettings, _inference, _startNotes, _styleMatch?.Profile.Settings, StyleLabel);
                foreach (var note in _startNotes) JwLogging.AppLog.Info("自動解析：開始設定 {Note} {File}", note, Path.GetFileName(_path));
                if (_styleMatch is { } sm) waiting.AddLog($"画法の記憶 {sm.Profile.Source}（類似 {sm.Similarity:0.00}）の設定から始めます");
                foreach (var note in _startNotes) waiting.AddLog("開始設定：" + note);
                if (!ApplySettingsHidden(AutoParseSettings.ToChanges(plan), jwProjectPathModel!.FloorName, AutoParseSettings.LianjieMethodOf(plan)))
                    return false;
                _usedSettings = plan;

                // 試行解析：項目ごとに候補の設定で実際に解析し、結果が最も良いものを採用する
                waiting.SetPhase("候補の設定で試しに解析しています");
                var start = ParseTrials.FromConsts();
                var saved = _styleMatch?.Profile.Settings ?? (opt.SavedSettings == null ? null : AutoParseSettings.ToTrial(opt.SavedSettings));
                string savedLabel = StyleLabel;
                var model = jwProjectPathModel!;
                try
                {
                    _trials = await Task.Run(() => ParseTrials.Run(model, start, saved, _inference, null, savedLabel, events));
                }
                catch (Exception ex)
                {
                    // 試行できなくても開始設定で解析できる
                    JwLogging.AppLog.Warn(ex, "自動解析：試行解析に失敗 {File}", Path.GetFileName(_path));
                    ParseTrials.Apply(start);
                    _trials = null;
                }
                if (IsDisposed) return false;
                if (_trials != null)
                {
                    JwLogging.AppLog.Info("自動解析：試行解析 {Count} 回、採用 {Chosen}（開始 {Start}）{Skipped}", _trials.Results.Count, _trials.Chosen, start, _trials.SkippedReason ?? "");
                    // 採用した設定で解析設定画面を確定し直す（PendingSettings＝保存する顧客設定も揃える）
                    if (_trials.Chosen != start
                        && !ApplySettingsHidden(AutoParseSettings.ToChanges(_trials.Chosen), jwProjectPathModel!.FloorName, _trials.Chosen.LianjieMethod))
                        return false;
                    _usedSettings = AutoParseSettings.FromTrials(opt.SavedSettings, _inference, _trials);
                }
                decided = true;
            }
            finally
            {
                if (decided && !IsDisposed)
                {
                    // 最後の採用の様子を少し見せてから本解析へ（Progress の通知が残っていれば先に反映される）
                    waiting.Finish("解析設定が決まりました。この設定で解析します");
                    await Task.Delay(600);
                }
                _parsing = false;
                if (!IsDisposed)
                {
                    if (decided)
                    {
                        // 2026年12月1日 本解析でもこの縮図を使う（ParseAsync で解析の手順の表示に切り替える）
                        _liveView = waiting;
                        _liveView.BackRequested += (s, e) => ShowLiveView(false);
                    }
                    else
                    {
                        uiSplitContainer1.Panel2.Controls.Remove(waiting);
                        waiting.Dispose();
                    }
                }
            }

            InitReparseButton();
            AddFloorInput();
            ShowSettingsStrip();
            await WarnIfFloorExistsAsync();
            return true;
        }

        // ── 2026年12月1日 解析の過程の表示（推定・試行・本解析。AutoParseLiveView） ──

        /// <summary>自動解析の過程の表示（自動解析でなければ null）。本解析の後も残し、「解析の過程」で開き直せる。</summary>
        private RGBControls.Controls.AutoParseLiveView? _liveView;
        /// <summary>本解析中：解析のメッセージを過程の表示にも出す。</summary>
        private bool _liveForward;
        private Button? _liveButton;

        /// <summary>過程の表示を解析結果の画面の上に出す／隠す。</summary>
        private void ShowLiveView(bool show)
        {
            if (_liveView == null || _liveView.IsDisposed) return;
            if (show)
            {
                if (_liveView.Parent == null) uiSplitContainer1.Panel2.Controls.Add(_liveView);
                _liveView.Visible = true;
                _liveView.BringToFront();
            }
            else _liveView.Visible = false;
            if (_liveButton != null) _liveButton.Text = show ? "解析結果を表示" : _liveButtonText;
        }

        private string _liveButtonText = "解析の過程";

        /// <summary>解析の後：「解析の過程」ボタン（要確認の梁があれば件数を出す）。</summary>
        private void AddLiveViewButton(JwShapeCommon.JwFileHandle h)
        {
            if (_liveView == null || _settingsStrip == null) return;
            int check = h.Beams?.Count(b => b.HasDroppedGExtraHole || b.MissingEndHole) ?? 0;
            check += h.LianjieShiftBlockedBeams.Count;
            _liveButtonText = check > 0 ? $"解析の過程（要確認 {check}）" : "解析の過程";
            if (_liveButton == null)
            {
                _liveButton = new Button { Dock = DockStyle.Right, AutoSize = true, Padding = new Padding(8, 0, 8, 0), FlatStyle = FlatStyle.System };
                _liveButton.Click += (s, e) => ShowLiveView(!_liveView.Visible);
                _autoTip.SetToolTip(_liveButton, "図面の縮図で解析の各ステップの結果を見直し、梁を指して梁番号・長さ・要確認を確認できます");
                _settingsStrip.Controls.Add(_liveButton);
            }
            _liveButton.Text = _liveView.Visible ? "解析結果を表示" : _liveButtonText;
        }

        /// <summary>この図面の画法の指紋（推定できなければ null）。保存時に画法として覚える。</summary>
        private double[]? _fingerprint;
        /// <summary>似ている画法（見つからなければ null）。</summary>
        private (StyleProfile Profile, double Similarity)? _styleMatch;

        private long? CustomerId => AutoImport?.SavedSettings?.JwCustomerDataId ?? jwProjectPathModel?.MainData?.JwCustomerDataId;

        /// <summary>試行・メモで「基準の設定」を呼ぶ名前。</summary>
        private string StyleLabel => _styleMatch != null ? "画法の記憶" : "顧客設定";

        /// <summary>
        /// 2026年11月29日 画法の記憶（StyleProfileStore）から、この図面に最も似た画法を探す。失敗しても解析は続ける。
        /// </summary>
        private void FindStyleMatch()
        {
            _fingerprint = null;
            _styleMatch = null;
            if (_inference == null) return;
            try
            {
                _fingerprint = DrawingFingerprint.Of(_inference);
                var store = StyleProfileStore.Load();
                _styleMatch = store.FindBest(_fingerprint, CustomerId);
                if (_styleMatch is { } m)
                {
                    JwLogging.AppLog.Info("自動解析：画法の記憶 {Source}（類似 {Sim:0.000}・{Uses} 回・顧客 {Customer}）の設定 {Settings} から開始 {File}",
                        m.Profile.Source, m.Similarity, m.Profile.Uses, m.Profile.CustomerId, m.Profile.Settings, Path.GetFileName(_path));
                }
                else JwLogging.AppLog.Info("自動解析：似ている画法なし（記憶 {Count} 件）{File}", store.Profiles.Count, Path.GetFileName(_path));
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "自動解析：画法の記憶を使えませんでした {File}", Path.GetFileName(_path));
                _styleMatch = null;
            }
        }

        /// <summary>解析結果を保存した後：この図面の画法と、使った設定を覚える（失敗しても保存は有効）。</summary>
        private void RememberStyle()
        {
            if (_fingerprint == null || _pendingSettings == null) return;
            try
            {
                var settings = AutoParseSettings.ToTrial(_pendingSettings);
                var store = StyleProfileStore.Load();
                var p = store.Remember(_fingerprint, _pendingSettings.JwCustomerDataId ?? CustomerId, settings, Path.GetFileName(_path));
                store.Save();
                JwLogging.AppLog.Info("画法の記憶に保存 {Source}（{Uses} 回目・記憶 {Count} 件）{Settings}", p.Source, p.Uses, store.Profiles.Count, settings);
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "画法の記憶に保存できませんでした {File}", Path.GetFileName(_path));
            }
        }

        /// <summary>解析設定画面を見せずに確定する（JwFileConsts に反映。顧客設定には保存しない）。</summary>
        private bool ApplySettingsHidden(IReadOnlyList<RGBControls.Forms.ColorInferenceForm.Change> changes, string? floorName,
                                         LianjieParsingMethod? lianjieMethod = null)
        {
            using var setting = new CustomerDesignSetting(jwProjectPathModel!)
            {
                AutoConfirm = true,
                PersistSettings = false,
                SkipFloorCheck = true,
                FloorNameOverride = floorName,
                ColorOverrides = changes,
                LianjieMethodOverride = lianjieMethod,
                NearSpliteMaxOverride = AutoImport?.SavedSettings == null ? AutoParseSettings.NewCustomerNearSpliteMax : null,
            };
            if (setting.ShowDialog(this) != DialogResult.OK || setting.PendingSettings == null) return false;
            _pendingSettings = setting.PendingSettings;
            // 2026年12月4日 下階柱・追加の穴は「なし（-1）」を画面のコンボで表せないため、採用値をここで直接反映する
            // （画面の確定は既定の色を入れるので、なしの組が既定の色の図形として解析されないように）
            if (changes.FirstOrDefault(c => c.Setting == "下階柱記号") is { } dp) JwFileConsts.BRParseColore = dp.Color;
            if (changes.FirstOrDefault(c => c.Setting == AutoParseSettings.AddedHoleSetting) is { } ah) ParseTrials.ApplyAddedHole(ah.Color);
            return true;
        }

        /// <summary>自動解析のときの「再解析」：今回使った設定を初期値にして解析設定画面を開く（顧客設定は結果の保存時に保存）。</summary>
        private CustomerDesignSetting CreateAutoReparseDialog() => new(jwProjectPathModel!)
        {
            PersistSettings = false,
            SkipFloorCheck = true,
            FloorNameOverride = _floorBox?.Text,
            ColorOverrides = _usedSettings == null ? null : AutoParseSettings.ToChanges(_usedSettings),
            LianjieMethodOverride = _usedSettings == null ? null : AutoParseSettings.LianjieMethodOf(_usedSettings),
        };

        /// <summary>再解析で設定画面を確定した後：使う設定を更新して上部の表示を変える。</summary>
        private void AfterAutoReparseDialog(CustomerDesignSetting dlg)
        {
            if (dlg.PendingSettings == null) return;
            _pendingSettings = dlg.PendingSettings;
            _usedSettings = AutoParseSettings.FromManual(dlg.PendingSettings, _inference);
            if (_trials != null) _trials.Chosen = ParseTrials.FromConsts(); // 試行結果の ★ を今の設定に合わせる
            ShowSettingsStrip();
        }

        /// <summary>「試行結果」：候補ごとの解析結果を見比べる。別の候補を選んだら、その項目だけ差し替えて解析し直す。</summary>
        private async Task ShowTrialsAsync()
        {
            if (_trials == null || _parsing) return;
            TrialResult? pick;
            using (var card = RGBControls.Controls.DrillWaitCard.Show(this, "試行結果を開いています…", "図を準備中"))
            using (var form = new RGBControls.Forms.ParseTrialsForm(_trials, Path.GetFileName(_path)))
            {
                card.CloseWhenReady(form);
                if (form.ShowDialog(this) != DialogResult.OK || form.Selected == null) return;
                pick = form.Selected;
            }
            var next = _trials.Chosen.With(pick.Role, pick.Color, pick.Method) with { LianjieMethod = pick.LianjieMethod ?? _trials.Chosen.LianjieMethod };
            if (!ApplySettingsHidden(AutoParseSettings.ToChanges(next), _floorBox?.Text ?? jwProjectPathModel!.FloorName, next.LianjieMethod))
                return;
            _trials.Chosen = next;
            _usedSettings = AutoParseSettings.FromTrials(AutoImport?.SavedSettings, _inference, _trials);
            ShowSettingsStrip();
            JwLogging.AppLog.Info("自動解析：試行結果から選び直し {Role} {Value} {File}", pick.Role, pick.Label, Path.GetFileName(_path));
            ResetForReparse();
            uiTextBox1.AppendText(Environment.NewLine + $"──────── 再解析（{pick.Role} {pick.Label}）────────" + Environment.NewLine);
            await ParseAsync();
        }

        /// <summary>
        /// 2026年12月4日「×の色の割当」：梁の中心線上の × の色（組）を一覧し、組ごとに下階柱／追加の穴／使わないを選び直して解析し直す。
        /// 選び直した組の値だけを差し替え、他の項目は採用済みの設定のまま。
        /// </summary>
        private async Task ShowCrossGroupsAsync()
        {
            if (_inference == null || _parsing) return;
            var cur = _trials?.Chosen ?? ParseTrials.FromConsts();
            var groups = _inference.CenterCrossGroups.Select(g => (g.Color, g.Count)).ToList();
            // 今の設定の色が組に無いとき（顧客設定から来た色など）も一覧に出して、外せるようにする
            foreach (var c in new[] { cur.DownPillar, cur.AddedHole })
                if (c >= 0 && groups.All(g => g.Color != c)) groups.Add((c, 0));
            TrialSettings next;
            using (var form = new RGBControls.Forms.CrossGroupRoleForm(groups, cur.DownPillar, cur.AddedHole, Path.GetFileName(_path)))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                next = cur with { DownPillar = form.DownPillar, AddedHole = form.AddedHole };
            }
            if (next == cur) return;
            if (!ApplySettingsHidden(AutoParseSettings.ToChanges(next), _floorBox?.Text ?? jwProjectPathModel!.FloorName, next.LianjieMethod))
                return;
            if (_trials != null)
            {
                _trials.Chosen = next;
                _usedSettings = AutoParseSettings.FromTrials(AutoImport?.SavedSettings, _inference, _trials);
            }
            else _usedSettings = AutoParseSettings.FromManual(_pendingSettings!, _inference);
            ShowSettingsStrip();
            JwLogging.AppLog.Info("自動解析：×の色の割当を変更 下階柱 lc{Down} 追加の穴 lc{Added} {File}", next.DownPillar, next.AddedHole, Path.GetFileName(_path));
            ResetForReparse();
            uiTextBox1.AppendText(Environment.NewLine + $"──────── 再解析（×の色の割当：下階柱 {RGBControls.Forms.ColorPreviewForm.ColorName(next.DownPillar)}・追加の穴 {RGBControls.Forms.ColorPreviewForm.ColorName(next.AddedHole)}）────────" + Environment.NewLine);
            await ParseAsync();
        }

        private void ShowSettingsStrip()
        {
            if (_usedSettings == null) return;
            if (_settingsStrip == null)
            {
                _settingsLabel = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };
                _settingsStrip = new Panel { Dock = DockStyle.Top, Height = 30 };
                _settingsStrip.Controls.Add(_settingsLabel);
                if (_trials != null)
                {
                    _trialsButton = new Button { Text = "試行結果", Dock = DockStyle.Right, AutoSize = true, Padding = new Padding(8, 0, 8, 0), FlatStyle = FlatStyle.System };
                    _trialsButton.Click += async (s, e) => await ShowTrialsAsync();
                    _autoTip.SetToolTip(_trialsButton, "候補の設定ごとの解析結果を見比べ、別の候補で解析し直せます");
                    _settingsStrip.Controls.Add(_trialsButton);
                }
                if (_inference is { CenterCrossGroups.Count: > 0 })
                {
                    var crossButton = new Button { Text = "×の色の割当", Dock = DockStyle.Right, AutoSize = true, Padding = new Padding(8, 0, 8, 0), FlatStyle = FlatStyle.System };
                    crossButton.Click += async (s, e) => await ShowCrossGroupsAsync();
                    _autoTip.SetToolTip(crossButton, "梁の中心線上の × の色を一覧し、下階柱・追加の穴のどちらかを選び直して解析し直せます");
                    _settingsStrip.Controls.Add(crossButton);
                }
                panel1.Controls.Add(_settingsStrip);
                panel1.Controls.SetChildIndex(_settingsStrip, 1); // ツールバー（panel2）の下、キャンバスの上
            }
            string text = AutoParseSettings.Describe(_usedSettings, out bool warn);
            if (_styleMatch is { } style && _usedSettings.All(r => r.Source != AutoParseSettings.Source.Manual))
                text = $"画法の記憶「{style.Profile.Source}」（類似 {style.Similarity:P0}）から開始　" + text;
            if (_trials?.FallbackReason is { } fallback)
            {
                text = "⚠ " + fallback + "　" + text;
                warn = true;
            }
            _settingsLabel!.Text = text;
            _settingsLabel.ForeColor = warn ? Color.FromArgb(0x8A, 0x4B, 0x00) : Color.FromArgb(0x2E, 0x7D, 0x32);
            _settingsStrip.BackColor = warn ? Color.FromArgb(0xFF, 0xF4, 0xD6) : Color.FromArgb(0xE8, 0xF5, 0xE9);
            _autoTip.SetToolTip(_settingsLabel, text + "\n\n" + string.Join("\n", _usedSettings.Select(r =>
                $"{r.Setting}：{(r.Adopted != null ? $"試行 {r.Adopted.Summary}／" : "")}" +
                $"{(r.Inferred is { Color: >= 0 } i ? $"推定 lc{i.Color}（確信度 {i.Confidence:P0}）{i.Evidence}" : "推定なし")}"))
                + (_startNotes.Count > 0 ? "\n\n図面に合わせた変更：\n" + string.Join("\n", _startNotes) : ""));
        }

        private void AddFloorInput()
        {
            if (_floorBox != null) return;
            var anchor = (Control?)_reparseButton ?? uiSymbolButton2;
            var font = SystemFonts.MessageBoxFont ?? Font;
            int x = anchor.Right + 24, y = anchor.Top;
            Label L(string t, int left) => new()
            {
                Text = t, AutoSize = false, Font = font, Location = new Point(left, y + 9),
                Size = TextRenderer.MeasureText(t, font) + new Size(4, 2),
            };

            var floorLabel = L("階名", x);
            _floorBox = new TextBox { Font = font, Width = 150, Location = new Point(floorLabel.Right + 4, y + 5), Text = jwProjectPathModel!.FloorName ?? "" };
            _floorBox.TextChanged += (s, e) => _floorBox.BackColor = SystemColors.Window;
            _autoTip.SetToolTip(_floorBox, "保存する階名（解析結果には影響しません）");
            anchor.Parent.Controls.AddRange(new Control[] { floorLabel, _floorBox });
        }

        private async Task<bool> FloorExistsAsync(string name)
        {
            long mainId = jwProjectPathModel!.MainData.Id;
            return await JwProjectMainService.FindSubData(t => t.FloorName == name && t.JwProjectMainDataId == mainId) != null;
        }

        private async Task WarnIfFloorExistsAsync()
        {
            if (_floorBox == null || string.IsNullOrWhiteSpace(_floorBox.Text)) return;
            if (!await FloorExistsAsync(_floorBox.Text)) return;
            _floorBox.BackColor = Color.MistyRose;
            _autoTip.SetToolTip(_floorBox, $"階「{_floorBox.Text}」は既に取り込まれています。保存する前に階名を変えてください。");
        }

        /// <summary>
        /// 「保存」の前：ツールバーの階名を解析結果に反映する。階名が空・重複なら知らせて false。
        /// </summary>
        private async Task<bool> ApplyFloorNameAsync()
        {
            if (AutoImport == null || _floorBox == null || _jwFileHandle == null) return true;
            string name = _floorBox.Text.Trim();
            if (name.Length == 0)
            {
                UiMsg.ShowWarning("階名を入力してください。");
                _floorBox.Focus();
                return false;
            }
            if (await FloorExistsAsync(name))
            {
                _floorBox.BackColor = Color.MistyRose;
                UiMsg.ShowWarning($"階「{name}」は、この工事に既に取り込まれています。\n上の「階名」を変えてから保存してください。");
                _floorBox.Focus();
                _floorBox.SelectAll();
                return false;
            }
            _jwFileHandle.SetFloorName(name);
            return true;
        }

        /// <summary>解析結果を保存した後：今回使った解析設定を顧客設定として保存する（失敗しても解析結果の保存は有効）。</summary>
        private async Task SavePendingSettingsAsync()
        {
            if (AutoImport == null || _pendingSettings == null) return;
            RememberStyle();
            try
            {
                await CustomerDesignSetting.SaveCustomerSettingsAsync(_pendingSettings);
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "顧客の解析設定の保存に失敗");
                UiMsg.ShowWarning("解析結果は保存しましたが、解析設定（顧客設定）の保存に失敗しました。\n次回は解析設定を確認してください。");
            }
        }
    }
}
