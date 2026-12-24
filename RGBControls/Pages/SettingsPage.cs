using JwSharedConfig.Config;
using RGBControls.Classes;
using RGBControls.Forms;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Pages
{
    /// <summary>「設定」画面の分類（左の一覧の順）。</summary>
    public enum SettingsSection { Output = 0, HoleRules = 1, Lianjie = 2, Experimental = 3, Database = 4, About = 5, Maintenance = 6 }

    /// <summary>
    /// 2026年12月15日 ソフト全体の設定（本機の appconfig.json）を 1 つの画面にまとめる（左メニュー「設定」）。
    /// 左に分類、右にその内容。分類ごとに保存する（反映の時期が「すぐ」「再解析後」と違うため、見出しに表示する）。
    /// 値・保存形式は従来のダイアログと同じ（画面の置き場所だけの変更。解析・出力の結果は変わらない）。
    /// 顧客ごとの解析設定（データベース）はここに含めない（顧客管理のまま）。
    /// </summary>
    public partial class SettingsPage : AppPage
    {
        private static readonly Color Ink = WorkbenchTheme.Ink;
        private static readonly Color Muted = WorkbenchTheme.Muted;
        private static readonly Color PageBack = WorkbenchTheme.PageBack;
        private const string FontName = WorkbenchTheme.FontName;

        /// <summary>見出しの反映時期の表示。Info = 表示のみの分類（保存しない）。</summary>
        private enum ApplyTiming { Immediate, AfterReparse, Info }

        private static readonly (SettingsSection Section, string Text, string Icon)[] Items =
        {
            (SettingsSection.Output, "出力", "ExportOutlined"),
            (SettingsSection.HoleRules, "穴の設定", "AimOutlined"),
            (SettingsSection.Lianjie, "連結の設定", "LinkOutlined"),
            (SettingsSection.Experimental, "試験機能", "ExperimentOutlined"),
            (SettingsSection.Database, "データベース", "DatabaseOutlined"), // 2026年12月24日 SQLite／SQL Server の切り替え（SettingsPage.Info.cs）
            (SettingsSection.About, "ライセンス・バージョン", "SafetyCertificateOutlined"), // 2026年12月15日 SettingsPage.Info.cs
            (SettingsSection.Maintenance, "メンテナンス", "ToolOutlined"), // 2026年12月15日 SettingsPage.Maintenance.cs
        };

        private readonly float _k;
        private readonly AntdUI.Menu _menu;
        private readonly Panel _content;
        private readonly Dictionary<SettingsSection, Control> _sections = new();
        private SettingsSection? _shown;
        private bool _menuSyncing;

        public SettingsPage()
        {
            Text = "設定";
            BackColor = PageBack;
            _k = DeviceDpi / 96f;

            _content = new Panel { Dock = DockStyle.Fill, BackColor = PageBack, Padding = new Padding(S(18), S(12), S(18), S(14)) };

            var side = new Panel { Dock = DockStyle.Left, Width = S(190), BackColor = Color.White, Padding = new Padding(S(8), S(12), S(8), S(12)) };
            _menu = new AntdUI.Menu { Dock = DockStyle.Fill, BackColor = Color.White, Font = new Font(FontName, 10.5f), Radius = 6 };
            foreach (var (section, text, icon) in Items)
                _menu.Items.Add(new AntdUI.MenuItem { Text = text, IconSvg = icon, Tag = section });
            _menu.SelectChanged += (s, e) =>
            {
                if (_menuSyncing || e.Value?.Tag is not SettingsSection section) return;
                ShowSection(section);
            };
            var caption = new WLabel
            {
                Text = "設定", Dock = DockStyle.Top, Height = S(40), ForeColor = Ink,
                Font = new Font(FontName, 14f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(S(8), 0, 0, 0),
            };
            side.Controls.Add(_menu);
            side.Controls.Add(caption);
            var line = new Panel { Dock = DockStyle.Left, Width = 1, BackColor = WorkbenchTheme.CardBorder };

            Controls.Add(_content);
            Controls.Add(line);
            Controls.Add(side);

            ShowSection(SettingsSection.Output);
        }

        private int S(float v) => WorkbenchTheme.Px(v, _k);

        /// <summary>分類を表示する（左の一覧の選択も合わせる）。</summary>
        public void ShowSection(SettingsSection section)
        {
            SyncMenu(section);
            if (_shown == section) return;
            if (!_sections.TryGetValue(section, out var view))
            {
                view = BuildSection(section);
                _sections[section] = view;
            }
            _content.SuspendLayout();
            _content.Controls.Clear(); // 作った分類は保持する（入力途中の値を残す）
            _content.Controls.Add(view);
            _content.ResumeLayout();
            _shown = section;
        }

        private void SyncMenu(SettingsSection section)
        {
            foreach (AntdUI.MenuItem item in _menu.Items)
            {
                if (item.Tag is not SettingsSection s || s != section) continue;
                if (item.Select) return;
                _menuSyncing = true;
                try { _menu.Select(item, false); }
                finally { _menuSyncing = false; }
                return;
            }
        }

        private Control BuildSection(SettingsSection section) => section switch
        {
            SettingsSection.Output => Section("出力", ApplyTiming.Immediate,
                "工事のファイルを書き出すフォルダと、CSV（加工機用）の穴の書式。", BuildOutput()),
            SettingsSection.HoleRules => Section("穴の設定", ApplyTiming.AfterReparse,
                "穴の由来ごとに、上・中・下のどこへ穴をあけるか（通常・最少の穴あけ方式）。", Reloadable(() => NewHolePanel())),
            SettingsSection.Lianjie => Section("連結の設定", ApplyTiming.AfterReparse,
                "連結（BR8）取付点の位置、200×200 勝方に接する梁符号の差し引き量、連結端点孔の CSV。", Reloadable(() => NewLianjiePanel())),
            SettingsSection.Experimental => Section("試験機能", ApplyTiming.AfterReparse,
                "動作を確認中の機能。実際の図面で結果を確かめてから使用してください。", BuildExperimental()),
            SettingsSection.Database => Section("データベース", ApplyTiming.Info,
                "データの保存先（ローカル SQLite／リモート SQL Server）。変更は再起動後に反映されます。", BuildDatabase()),
            SettingsSection.About => Section("ライセンス・バージョン", ApplyTiming.Info,
                "この PC のライセンスと、プログラムのバージョン。", BuildAbout()),
            SettingsSection.Maintenance => Section("メンテナンス", ApplyTiming.Info,
                "設定のバックアップ・取り込み、検証データ、画面の記憶の消去。", BuildMaintenance()),
            _ => new Panel(),
        };

        /// <summary>分類の見出し（名前・反映の時期・説明）＋内容。</summary>
        private Control Section(string title, ApplyTiming timing, string description, Control body)
        {
            var root = new Panel { Dock = DockStyle.Fill, BackColor = PageBack };
            var header = new Panel { Dock = DockStyle.Top, Height = S(64), BackColor = PageBack };
            var titleLabel = new WLabel { Text = title, AutoSize = true, ForeColor = Ink, Font = new Font(FontName, 17f, FontStyle.Bold), Location = new Point(0, S(4)) };
            bool now = timing == ApplyTiming.Immediate;
            var badge = new WLabel
            {
                Text = now ? "保存するとすぐに反映" : "保存後に再解析したデータから反映",
                AutoSize = true, Padding = new Padding(S(8), S(3), S(8), S(3)), Font = new Font(FontName, 9.5f),
                ForeColor = now ? WorkbenchTheme.Green : WorkbenchTheme.Orange,
                BackColor = now ? Color.FromArgb(234, 247, 238) : Color.FromArgb(255, 244, 228),
            };
            var desc = new WLabel { Text = description, AutoSize = true, ForeColor = Muted, Font = new Font(FontName, 10f) };
            header.Controls.Add(titleLabel);
            if (timing != ApplyTiming.Info) header.Controls.Add(badge); // 表示のみの分類は反映時期を出さない
            header.Controls.Add(desc);
            header.Layout += (s, e) =>
            {
                badge.Location = new Point(titleLabel.Right + S(12), titleLabel.Top + (titleLabel.Height - badge.Height) / 2);
                desc.Location = new Point(0, titleLabel.Bottom + S(4));
            };
            root.Controls.Add(body);
            root.Controls.Add(header);
            return root;
        }

        /// <summary>白いカードに部品を載せ、「元に戻す」で作り直す（保存済みの値を読み直す）。</summary>
        private Control Reloadable(Func<Control> create)
        {
            var card = WorkbenchTheme.Card(new Padding(0));
            card.Padding = new Padding(S(4));
            void Load()
            {
                card.SuspendLayout();
                foreach (Control old in card.Controls.Cast<Control>().ToList()) old.Dispose();
                var c = create();
                c.Dock = DockStyle.Fill;
                c.BackColor = Color.White;
                card.Controls.Add(c);
                card.ResumeLayout();
            }
            _reloaders[card] = Load;
            Load();
            return card;
        }

        private readonly Dictionary<Control, Action> _reloaders = new();

        private void Reload(Control part)
        {
            for (Control? c = part; c != null; c = c.Parent)
                if (_reloaders.TryGetValue(c, out var load)) { BeginInvoke(load); return; }
        }

        private Control NewHolePanel()
        {
            var p = new HoleFlagRulePanel();
            p.RevertRequested += (s, e) => Reload(p);
            return p;
        }

        private Control NewLianjiePanel()
        {
            var p = new LianjieOffsetPanel();
            p.RevertRequested += (s, e) => Reload(p);
            return p;
        }

        #region 出力

        private Control BuildOutput()
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = PageBack,
            };
            flow.Controls.Add(BuildExportRootCard());
            flow.Controls.Add(BuildCsvCard());
            return flow;
        }

        private Control BuildExportRootCard()
        {
            var card = FixedCard(S(720), S(150));
            var title = WorkbenchTheme.SectionTitle("出力フォルダ", _k);
            var path = new WLabel
            {
                AutoSize = false, Location = new Point(S(14), S(42)), Size = new Size(S(690), S(26)),
                Font = new Font(FontName, 10.5f), ForeColor = Ink, AutoEllipsis = true,
            };
            var note = new WLabel
            {
                Text = "工事の作業フォルダの既定は「このフォルダ\\工事名」。作業フォルダが決まっている工事は、そのままの場所に出力します。",
                AutoSize = false, Location = new Point(S(14), S(70)), Size = new Size(S(690), S(22)), Font = new Font(FontName, 9.5f), ForeColor = Muted,
            };
            void UpdatePath() => path.Text = ProjectWorkFolder.ExportRoot ?? "（未設定）";
            UpdatePath();
            ProjectWorkFolder.ExportRootChanged += UpdatePath;
            card.Disposed += (s, e) => ProjectWorkFolder.ExportRootChanged -= UpdatePath;

            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Location = new Point(S(8), S(100)), BackColor = Color.Transparent };
            buttons.Controls.Add(WorkbenchTheme.ActionButton("変更…", AntdUI.TTypeMini.Primary, () => ProjectWorkFolder.PickExportRoot(FindForm()), _k));
            buttons.Controls.Add(WorkbenchTheme.ActionButton("フォルダを開く", AntdUI.TTypeMini.Default, () =>
            {
                if (ProjectWorkFolder.ExportRoot is { } cur) ProjectWorkFolder.OpenFolder(cur);
                else ShowWarningTip("出力フォルダが未設定です。");
            }, _k, ghost: true));

            card.Controls.Add(buttons);
            card.Controls.Add(note);
            card.Controls.Add(path);
            card.Controls.Add(title);
            return card;
        }

        private Control BuildCsvCard()
        {
            var card = FixedCard(S(720), S(100));
            var title = WorkbenchTheme.SectionTitle("CSV 出力", _k);
            var host = new Panel { Location = new Point(S(14), S(40)), AutoSize = true, BackColor = Color.White };
            CsvSettings? form = null;
            void Load()
            {
                form?.Dispose();
                form = new CsvSettings(null!) { Location = new Point(0, 0) };
                // ダイアログ用の見出し（「CsvSettings」の区切り線）はカードの見出しと重なるので出さない
                host.Controls.Add(form); // 先に載せる（文字に合わせた拡大がここで済む）
                if (form.Controls["divider1"] is Control divider)
                {
                    divider.Visible = false;
                    form.Top = -divider.Height; // 区切り線の分の空きを詰める
                }
                card.Height = host.Top + form.Bottom + S(70);
            }
            Load();

            var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Color.Transparent, Anchor = AnchorStyles.Left | AnchorStyles.Bottom };
            buttons.Controls.Add(WorkbenchTheme.ActionButton("保存", AntdUI.TTypeMini.Primary, () =>
            {
                try
                {
                    SettingsApplier.SaveCsv(form!);
                    ShowSuccessTip("CSV 出力の設定を保存しました（次の CSV 出力から反映されます）。");
                }
                catch (Exception ex)
                {
                    ShowErrorTip("設定を保存できませんでした：" + ex.Message);
                }
            }, _k));
            buttons.Controls.Add(WorkbenchTheme.ActionButton("元に戻す", AntdUI.TTypeMini.Default, () => BeginInvoke((Action)Load), _k, ghost: true));
            card.Layout += (s, e) => buttons.Location = new Point(S(8), card.Height - buttons.Height - S(14));

            card.Controls.Add(buttons);
            card.Controls.Add(host);
            card.Controls.Add(title);
            return card;
        }

        #endregion

        #region 試験機能

        private Control BuildExperimental()
        {
            var card = FixedCard(S(720), S(150));
            var title = WorkbenchTheme.SectionTitle("退化矩形を除外", _k);
            var sw = new AntdSwitch
            {
                ActiveText = "除外", InActiveText = "しない",
                Active = AppConfigManager.Current.Parse.ExcludeDegenerateRectangles,
                Location = new Point(S(14), S(44)), Size = new Size(S(100), S(32)),
            };
            var note = new WLabel
            {
                Text = "梁色で描かれた小さな記号などから生じる、面積 0 の候補矩形（頂点が重複）を梁として扱いません。\n" +
                       "オンにすると解析結果が毎回同じになりますが、梁の本数が減ります。切り替えるとすぐに保存され、再解析したデータから反映されます。",
                AutoSize = false, Location = new Point(S(14), S(84)), Size = new Size(S(690), S(50)), Font = new Font(FontName, 9.5f), ForeColor = Muted,
            };
            sw.ValueChanged += (s, value) =>
            {
                try
                {
                    SettingsApplier.SaveExcludeDegenerate(value);
                    ShowSuccessTip(value ? "退化矩形を除外します（再解析したデータから）。" : "退化矩形を除外しません（再解析したデータから）。");
                }
                catch (Exception ex)
                {
                    ShowErrorTip("設定を保存できませんでした：" + ex.Message);
                }
            };
            card.Controls.Add(note);
            card.Controls.Add(sw);
            card.Controls.Add(title);
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = PageBack };
            flow.Controls.Add(card);
            return flow;
        }

        #endregion

        /// <summary>縦に並べる白いカード（幅・高さ固定）。</summary>
        private Panel FixedCard(int width, int height)
        {
            var card = WorkbenchTheme.Card(new Padding(0, 0, 0, S(14)));
            card.Dock = DockStyle.None;
            card.Size = new Size(width, height);
            return card;
        }
    }
}
