using JwCore;
using RGBControls.Classes;

namespace RGBControls.Forms
{
    /// <summary>
    /// 2026年11月22日 工事の「一括出力」の指定画面（出力の種類・階・出力先）。出力そのものは各出力の既存処理を使う。
    /// 2026年12月11日 CSV だけの画面（CsvExportForm）と共用：csvOnly のときは「出力する種類」を出さない。
    /// </summary>
    public class BatchExportForm : Form
    {
        public enum Kind { BeamJw, BanzukeTop, BanzukeBottom, Brace, Csv, Kanamono }

        public static readonly (Kind Kind, string Name)[] Kinds =
        {
            (Kind.BeamJw, "梁JW（梁ごとの図）"),
            (Kind.BanzukeTop, "番付図上JW"),
            (Kind.BanzukeBottom, "番付図下JW"),
            (Kind.Brace, "ブレース施工図"),
            (Kind.Kanamono, "金物伏図JW"), // 2026年12月21日
            (Kind.Csv, "梁製造CSV"),
        };

        public const string FolderKey = "Batch";

        private readonly CheckedListBox _kinds;
        private readonly CheckedListBox _floors;
        private readonly TextBox _folder;
        private readonly List<JwProjectSubData> _subs;

        private readonly bool _csvOnly;

        public List<Kind> SelectedKinds => _csvOnly ? new List<Kind> { Kind.Csv } : _kinds.CheckedIndices.Cast<int>().Select(i => Kinds[i].Kind).ToList();

        /// <summary>2026年12月10日 勾选的楼层，按勾选的顺序（出力顺・CSV 序号的顺序）。初始全选时为列表顺序。</summary>
        public List<JwProjectSubData> SelectedFloors => _checkOrder.Select(i => _subs[i]).ToList();
        public string Folder => _folder.Text;

        /// <summary>2026年12月10日 CSV：多个楼层写到同一个文件（序号跨楼层连续）。仅 CSV 勾选且 2 个以上楼层时有效。</summary>
        public bool CsvSingleFile => CsvOptionsActive && _rbSingle.Checked;

        /// <summary>2026年12月10日 CSV：分文件时序号跨文件延续（只计实际导出的楼层）。</summary>
        public bool CsvContinueNumbering => CsvOptionsActive && _rbSeparate.Checked && _chkContinue.Checked;

        private bool CsvOptionsActive => SelectedKinds.Contains(Kind.Csv) && _checkOrder.Count >= 2;

        private readonly List<int> _checkOrder = new();
        private readonly Label _orderLabel;
        private readonly GroupBox _csvBox;
        private readonly RadioButton _rbSeparate = new() { Text = "階ごとに別ファイル", AutoSize = true, Checked = true };
        private readonly RadioButton _rbSingle = new() { Text = "1 つのファイルにまとめる（連番は階をまたいで続く）", AutoSize = true };
        private readonly CheckBox _chkContinue = new() { Text = "連番を前の階のファイルから続ける", AutoSize = true };

        /// <summary>2026年12月5日 出力する工事フォルダ（作業フォルダのときはそのもの、従来の選択なら「選んだフォルダ\工事名」）。</summary>
        public string ProjectFolder => _workFolderMode ? Folder : Path.Combine(Folder, _projectName);

        private readonly bool _workFolderMode;
        private readonly string _projectName;

        /// <param name="workFolder">2026年12月5日 工事の作業フォルダ（null なら従来どおり出力先を選ぶ）。</param>
        public BatchExportForm(JwProjectMainData main, IEnumerable<JwProjectSubData> floors, string? workFolder = null)
            : this(main, floors, workFolder, csvOnly: false) { }

        protected BatchExportForm(JwProjectMainData main, IEnumerable<JwProjectSubData> floors, string? workFolder, bool csvOnly)
        {
            _csvOnly = csvOnly;
            string title = csvOnly ? "CSV出力" : "一括出力";
            _workFolderMode = workFolder != null;
            _projectName = main.ProjectName;
            float k = DeviceDpi / 96f;
            _subs = floors.OrderBy(s => s.FloorName, StringComparer.Ordinal).ToList();
            Text = $"{title}　{main.ProjectName}";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft Sans Serif", 10.5f); // UiFont が日本語 UI フォントへ置き換える
            ClientSize = new Size((int)(620 * k), (int)(590 * k));

            _kinds = new CheckedListBox { CheckOnClick = true, IntegralHeight = false, Dock = DockStyle.Fill };
            foreach (var (_, name) in Kinds) _kinds.Items.Add(name, true);
            var kindBox = new GroupBox { Text = "出力する種類", Dock = DockStyle.Left, Width = (int)(260 * k), Padding = new Padding(6) };
            kindBox.Controls.Add(_kinds);

            _floors = new CheckedListBox { CheckOnClick = true, IntegralHeight = false, Dock = DockStyle.Fill };
            foreach (var s in _subs) _floors.Items.Add(s.FloorName ?? "", true);
            var allOn = new LinkLabel { Text = "すべて選択", AutoSize = true };
            var allOff = new LinkLabel { Text = "すべて解除", AutoSize = true, Margin = new Padding(12, 3, 3, 3) };
            allOn.LinkClicked += (s, e) => { for (int i = 0; i < _floors.Items.Count; i++) _floors.SetItemChecked(i, true); };
            allOff.LinkClicked += (s, e) => { for (int i = 0; i < _floors.Items.Count; i++) _floors.SetItemChecked(i, false); };
            var floorLinks = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = (int)(26 * k) };
            floorLinks.Controls.AddRange(new Control[] { allOn, allOff });
            // 2026年12月10日 出力順＝勾选的顺序（CSV の連番もこの順）。初始全选时为列表顺序
            for (int i = 0; i < _subs.Count; i++) _checkOrder.Add(i);
            _orderLabel = new Label { Dock = DockStyle.Bottom, Height = (int)(40 * k), ForeColor = Color.DimGray, AutoEllipsis = true };
            _floors.ItemCheck += (s, e) =>
            {
                _checkOrder.Remove(e.Index);
                if (e.NewValue == CheckState.Checked) _checkOrder.Add(e.Index);
                UpdateOrderAndCsvOptions();
            };
            var floorBox = new GroupBox { Text = "出力する階（チェックした順に出力）", Dock = DockStyle.Fill, Padding = new Padding(6) };
            floorBox.Controls.Add(_floors);
            floorBox.Controls.Add(_orderLabel);
            floorBox.Controls.Add(floorLinks);

            var lists = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 8, 10, 0) };
            lists.Controls.Add(floorBox);
            if (!csvOnly)
            {
                lists.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
                lists.Controls.Add(kindBox);
            }

            _folder = new TextBox { ReadOnly = true, Width = (int)(450 * k), Text = workFolder ?? ExportFolders.Get(FolderKey) ?? "" };
            var browse = new Button { Text = "参照…", AutoSize = true };
            browse.Click += (s, e) =>
            {
                using var d = new FolderBrowserDialog();
                if (_workFolderMode)
                {
                    // 今回だけ別の工事フォルダへ（作業フォルダの設定は変えない）
                    if (Directory.Exists(_folder.Text)) d.SelectedPath = _folder.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) _folder.Text = d.SelectedPath;
                }
                else if (ExportFolders.Show(d, FolderKey) == DialogResult.OK) _folder.Text = d.SelectedPath;
            };
            var folderRow = new FlowLayoutPanel { Dock = DockStyle.Top, Height = (int)(34 * k), WrapContents = false };
            folderRow.Controls.AddRange(new Control[] { new Label { Text = "出力先", AutoSize = true, Margin = new Padding(3, 7, 6, 0) }, _folder, browse });
            var note = new Label
            {
                Dock = DockStyle.Top,
                Height = (int)(44 * k),
                ForeColor = Color.DimGray,
                Text = (_workFolderMode ? "工事の作業フォルダへ" : $"出力先の下に「{main.ProjectName}」フォルダを作り、")
                     + $"階ごとに {(csvOnly ? "csv" : "jww／csv")} フォルダへ出力します（同名のファイルがあれば開始前に確認します。それ以外のファイルは消しません）。",
            };
            // 2026年12月10日 梁製造CSV の出力方法（CSV を選び、階を 2 つ以上選んだときだけ有効）
            var csvRows = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            _chkContinue.Margin = new Padding((int)(24 * k), 0, 3, 3);
            csvRows.Controls.AddRange(new Control[] { _rbSeparate, _chkContinue, _rbSingle });
            _csvBox = new GroupBox { Text = "梁製造CSV の出力方法（複数の階）", Dock = DockStyle.Fill, Padding = new Padding(8, 4, 8, 4) };
            _csvBox.Controls.Add(csvRows);
            var csvPanel = new Panel { Dock = DockStyle.Bottom, Height = (int)(110 * k), Padding = new Padding(10, 6, 10, 0) };
            csvPanel.Controls.Add(_csvBox);
            _rbSeparate.CheckedChanged += (s, e) => _chkContinue.Enabled = _csvBox.Enabled && _rbSeparate.Checked;
            // ItemCheck は変更前に呼ばれるので、反映後に更新する
            _kinds.ItemCheck += (s, e) => BeginInvoke(new Action(UpdateOrderAndCsvOptions));

            var folderPanel = new Panel { Dock = DockStyle.Bottom, Height = (int)(84 * k), Padding = new Padding(10, 6, 10, 0) };
            folderPanel.Controls.Add(note);
            folderPanel.Controls.Add(folderRow);

            var ok = new Button { Text = "出力", AutoSize = true, Padding = new Padding(16, 2, 16, 2) };
            var cancel = new Button { Text = "キャンセル", AutoSize = true, Padding = new Padding(16, 2, 16, 2), DialogResult = DialogResult.Cancel };
            ok.Click += (s, e) =>
            {
                string? err = SelectedKinds.Count == 0 ? "出力する種類を選んでください。"
                            : SelectedFloors.Count == 0 ? "出力する階を選んでください。"
                            : string.IsNullOrEmpty(Folder) || (!_workFolderMode && !Directory.Exists(Folder)) ? "出力先のフォルダを選んでください。"
                            : null;
                if (err != null) { MessageBox.Show(this, err, title, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                DialogResult = DialogResult.OK;
            };
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = (int)(48 * k) };
            bottom.Controls.AddRange(new Control[] { ok, cancel });
            bottom.Layout += (s, e) =>
            {
                cancel.Location = new Point(bottom.ClientSize.Width - cancel.Width - 12, (int)(8 * k));
                ok.Location = new Point(cancel.Left - ok.Width - 8, cancel.Top);
            };
            CancelButton = cancel;

            Controls.Add(lists);
            Controls.Add(csvPanel);
            Controls.Add(folderPanel);
            Controls.Add(bottom);
            UpdateOrderAndCsvOptions();
        }

        /// <summary>2026年12月10日 出力順の表示と、CSV 出力方法の有効／無効を更新する。</summary>
        private void UpdateOrderAndCsvOptions()
        {
            _orderLabel.Text = _checkOrder.Count == 0 ? "出力順：（階が選ばれていません）"
                : "出力順：" + string.Join(" → ", _checkOrder.Select(i => _subs[i].FloorName));
            bool active = CsvOptionsActive;
            _csvBox.Enabled = active;
            _chkContinue.Enabled = active && _rbSeparate.Checked;
        }
    }
}
