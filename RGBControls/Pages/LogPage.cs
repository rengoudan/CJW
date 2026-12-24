using JwLogging;
using RGBControls.Errors;

namespace RGBControls.Pages
{
    using RGBControls.Classes;
    /// <summary>
    /// 日志查看页（导航栏「ログ」）。读取 %LocalAppData%\RGBJW\logs 下的日志文件，
    /// 可按日期、级别、关键字筛选，选中一行在下方显示完整内容（含堆栈）。纯代码构建。
    /// </summary>
    public class LogPage : AppPage
    {
        private const int MaxRows = 5000;

        private readonly float _k;
        private readonly AntdUI.Select _fileBox;
        private readonly AntdUI.Select _levelBox;
        private readonly AntdUI.Input _keywordBox;
        private readonly ListView _list;
        private readonly TextBox _detail;
        private readonly Label _status;
        private List<LogEntry> _entries = new();
        private List<FileItem> _files = new();
        private bool _filling;

        private static readonly (string Text, LogLevelKind Min)[] Levels =
        {
            ("すべて", LogLevelKind.Debug),
            ("情報以上", LogLevelKind.Info),
            ("警告以上", LogLevelKind.Warning),
            ("エラーのみ", LogLevelKind.Error),
        };

        private int S(float v) => WorkbenchTheme.Px(v, _k);

        private FileItem? Current => _fileBox.SelectedIndex >= 0 && _fileBox.SelectedIndex < _files.Count ? _files[_fileBox.SelectedIndex] : null;

        /// <summary>2026年12月24日 ほかの画面と同じ見た目（見出し・操作ボタン・白いカード）にそろえた。機能は従来どおり。</summary>
        public LogPage()
        {
            Text = "ログ";
            _k = DeviceDpi / 96f;
            BackColor = WorkbenchTheme.PageBack;
            var font = new Font(WorkbenchTheme.FontName, 10f);

            _fileBox = new AntdUI.Select { List = true, Size = new Size(S(170), S(38)), Font = font };
            _levelBox = new AntdUI.Select { List = true, Size = new Size(S(140), S(38)), Font = font };
            _levelBox.Items.AddRange(Levels.Select(l => (object)l.Text).ToArray());
            _levelBox.SelectedIndex = 2; // 默认「警告以上」
            _keywordBox = new AntdUI.Input { Size = new Size(S(280), S(38)), PlaceholderText = "キーワード（Enter で検索）", Font = font, AllowClear = true };

            _fileBox.SelectedIndexChanged += (s, e) => { if (!_filling) LoadSelectedFile(); };
            _levelBox.SelectedIndexChanged += (s, e) => ApplyFilter();
            _keywordBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyFilter(); e.SuppressKeyPress = true; } };

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                Font = font,
                SmallImageList = new ImageList { ImageSize = new Size(1, S(30)) }, // 行の高さ
            };
            _list.Columns.Add("時刻", S(170));
            _list.Columns.Add("レベル", S(90));
            _list.Columns.Add("メッセージ", S(900));
            _list.SizeChanged += (s, e) => _list.Columns[2].Width = Math.Max(S(300), _list.ClientSize.Width - _list.Columns[0].Width - _list.Columns[1].Width - S(2));
            _list.SelectedIndexChanged += (s, e) =>
                _detail!.Text = _list.SelectedItems.Count > 0 ? ((LogEntry)_list.SelectedItems[0].Tag!).FullText : "";

            _detail = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font(FontFamily.GenericMonospace, 9f),
            };
            _status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0), ForeColor = WorkbenchTheme.Muted, Font = new Font(WorkbenchTheme.FontName, 9.5f) };

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = WorkbenchTheme.PageBack,
                Padding = new Padding(S(18), S(12), S(18), S(8)),
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(58)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 62));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 38));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(28)));
            root.Controls.Add(BuildHeader(), 0, 0);

            var filter = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Color.White, Padding = new Padding(S(8), S(8), S(8), S(6)) };
            filter.Controls.Add(MakeLabel("日付"));
            filter.Controls.Add(_fileBox);
            filter.Controls.Add(MakeLabel("レベル"));
            filter.Controls.Add(_levelBox);
            filter.Controls.Add(_keywordBox);
            filter.Controls.Add(WorkbenchTheme.ActionButton("検索", AntdUI.TTypeMini.Default, ApplyFilter, _k));
            var listCard = WorkbenchTheme.Card(new Padding(0, 0, 0, S(6)));
            listCard.Controls.Add(_list);
            listCard.Controls.Add(filter);
            root.Controls.Add(listCard, 0, 1);

            var detailCard = WorkbenchTheme.Card(new Padding(0, S(6), 0, 0));
            var detailHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(S(10), 0, S(4), S(4)) };
            detailHost.Controls.Add(_detail);
            detailCard.Controls.Add(detailHost);
            detailCard.Controls.Add(WorkbenchTheme.SectionTitle("選んだ行の全文", _k));
            root.Controls.Add(detailCard, 0, 2);
            root.Controls.Add(_status, 0, 3);
            Controls.Add(root);
        }

        // 每次切换到本页时自动刷新（VisibleChanged は差し替えで入ったときに発生しない）
        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null) RefreshFiles();
        }

        private Control BuildHeader()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            panel.Controls.Add(new Label { Text = "ログ", AutoSize = true, ForeColor = WorkbenchTheme.Ink, Font = new Font(WorkbenchTheme.FontName, 17f, FontStyle.Bold), Location = new Point(0, S(6)) });
            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Color.Transparent };
            actions.Controls.Add(WorkbenchTheme.ActionButton("サポート用に保存", AntdUI.TTypeMini.Default, () => SupportTools.SaveSupportPackage(this), _k));
            actions.Controls.Add(WorkbenchTheme.ActionButton("ログフォルダを開く", AntdUI.TTypeMini.Default, () => SupportTools.OpenLogFolder(this), _k));
            actions.Controls.Add(WorkbenchTheme.ActionButton("更新", AntdUI.TTypeMini.Default, RefreshFiles, _k, ghost: true));
            panel.Controls.Add(actions);
            actions.SizeChanged += (s, e) => panel.PerformLayout();
            panel.Layout += (s, e) => actions.Location = new Point(Math.Max(0, panel.ClientSize.Width - actions.Width - S(10)), 0);
            return panel;
        }

        private Label MakeLabel(string text) =>
            new() { Text = text, AutoSize = true, Margin = new Padding(S(6), S(10), S(2), 0), ForeColor = WorkbenchTheme.Ink, Font = new Font(WorkbenchTheme.FontName, 10f) };

        private void RefreshFiles()
        {
            var keep = Current;
            var files = AppLog.GetRecentLogFiles(30).Select(f => new FileItem(f)).ToList();

            _filling = true;
            _files = files;
            _fileBox.Items.Clear();
            _fileBox.Items.AddRange(files.Select(f => (object)f.ToString()).ToArray());
            if (files.Count == 0) _fileBox.SelectedIndex = -1;
            _filling = false;

            if (files.Count == 0)
            {
                _entries.Clear();
                ApplyFilter();
                return;
            }
            var idx = keep == null ? 0 : Math.Max(0, files.FindIndex(f => f.File.FullName == keep.File.FullName));
            _filling = true;
            _fileBox.SelectedIndex = idx;
            _filling = false;
            LoadSelectedFile();
        }

        private void LoadSelectedFile()
        {
            if (Current is not { } item) return;
            try
            {
                _entries = LogReader.Read(item.File.FullName);
            }
            catch (Exception ex)
            {
                AppLog.Warn(ex, "ログファイルの読み込みに失敗 {Path}", item.File.FullName);
                _entries = new List<LogEntry>();
                _status.Text = $"ログファイルを読み込めませんでした: {ex.Message}";
                return;
            }
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            var min = Levels[Math.Max(0, _levelBox.SelectedIndex)].Min;
            var kw = _keywordBox.Text.Trim();

            var rows = _entries
                .Where(e => e.Level >= min)
                .Where(e => kw.Length == 0 || e.FullText.Contains(kw, StringComparison.OrdinalIgnoreCase))
                .Reverse() // 新的在上
                .Take(MaxRows)
                .ToList();

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var e in rows)
            {
                var it = new ListViewItem(new[] { e.Time.ToString("MM-dd HH:mm:ss.fff"), LevelText(e.Level), e.Message }) { Tag = e };
                if (e.Level >= LogLevelKind.Error) it.ForeColor = Color.Firebrick;
                else if (e.Level == LogLevelKind.Warning) it.ForeColor = Color.DarkOrange;
                _list.Items.Add(it);
            }
            _list.EndUpdate();
            _detail.Text = "";

            int errors = _entries.Count(e => e.Level >= LogLevelKind.Error);
            int warns = _entries.Count(e => e.Level == LogLevelKind.Warning);
            _status.Text = $"表示 {rows.Count} 件 / 全 {_entries.Count} 件（エラー {errors}・警告 {warns}）" +
                           (rows.Count >= MaxRows ? $"　※最新 {MaxRows} 件のみ表示" : "") +
                           $"　保存先: {AppLog.LogDir}";
        }

        private static string LevelText(LogLevelKind l) => l switch
        {
            LogLevelKind.Debug => "デバッグ",
            LogLevelKind.Info => "情報",
            LogLevelKind.Warning => "警告",
            LogLevelKind.Error => "エラー",
            LogLevelKind.Fatal => "致命的",
            _ => l.ToString(),
        };

        private sealed class FileItem
        {
            public FileInfo File { get; }
            public FileItem(FileInfo f) => File = f;
            // rgbjw-20261121.log → 2026-11-21（同日因超 50MB 分割的 rgbjw-20261121_001.log 也能显示）
            public override string ToString()
            {
                var name = Path.GetFileNameWithoutExtension(File.Name).Replace("rgbjw-", "");
                return name.Length >= 8 && DateTime.TryParseExact(name[..8], "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out var d)
                    ? d.ToString("yyyy-MM-dd") + name[8..]
                    : name;
            }
        }
    }
}
