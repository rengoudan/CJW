using JwCore;
using JwLogging;
using JwServices;
using JwShapeCommon;
using RGBControls.Classes;
using RGBJWMain.Pages;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年11月27日 データ管理（基礎データ）を再構成（ワークベンチ・顧客管理と同じ見た目・操作の流れ）。
    /// 2026年12月6日 操作を「対象のそば」に整理（設計生産管理の担当者が、どれに対する操作か迷わないように）。
    /// ・上段：見出し・［＋ 種類を追加］［穴の設定］［更新］（画面全体の操作だけ）
    /// ・数字カード（データの種類・登録データ（全体）・要確認）。「要確認」を押すと、単価が 0、または梁の幅が
    ///   未設定のデータを種類をまたいで右に一覧する（もう一度押すと解除）。予算で正しく選べないデータを先に直すため。
    /// ・左：データの種類（件数・要確認の数）＋［編集］［削除］
    /// ・右：選んだ種類のデータ＋検索＋［＋ データを追加］［編集］［削除］
    /// 操作：開いたときは先頭の種類を選ぶ。行のダブルクリック／Enter／F2 で編集、Delete で削除（いま操作している一覧が対象）、
    ///       Ctrl+N でデータを追加（種類を選んでいないときは種類を追加）、Ctrl+F で検索、F5 で更新。
    /// 追加した種類・データは選んだ状態にする。種類を追加したら、続けてデータを追加するか確認する。
    /// </summary>
    public partial class NewBaseDataPage : BasePage
    {
        /// <summary>左の一覧の 1 行（件数・要確認の数は読み込んだデータから数える）。</summary>
        private sealed class TypeRow
        {
            public TypeRow(JwMaterialTypeData data, int count, int issues)
            {
                Data = data;
                Count = count;
                IssueCount = issues;
            }

            public JwMaterialTypeData Data { get; }
            public string Id => Data.Id;
            public string MaterialTypeName => Data.MaterialTypeName ?? "";
            public string Category => Data.MaterialType.ToString();
            public int Count { get; }
            public int IssueCount { get; }
        }

        private const string FontName = WorkbenchTheme.FontName;
        private static readonly Color Ink = WorkbenchTheme.Ink;
        private static readonly Color Muted = WorkbenchTheme.Muted;
        private static readonly Color PageBack = WorkbenchTheme.PageBack;
        private static readonly Color Orange = WorkbenchTheme.Orange;

        private float _k = 1f;
        private bool _loading, _reloadAgain, _issueMode;
        private List<TypeRow> _types = new();
        private List<JwMaterialData> _materials = new();
        private Dictionary<string, List<JwMaterialData>> _byType = new();
        private List<JwMaterialData> _shownMaterials = new();
        private TypeRow? _selected;
        private JwMaterialData? _selectedMaterial;

        private TableLayoutPanel _root = null!;
        private WLabel _subtitle = null!, _typeTitle = null!, _materialTitle = null!;
        private readonly WLabel[] _kpiValues = new WLabel[3];
        private readonly WLabel[] _kpiSubs = new WLabel[3];
        private readonly Panel[] _kpiCards = new Panel[3];
        private AntdUI.Table _typeTable = null!, _materialTable = null!;
        private AntdUI.Input _search = null!;
        private AntdUI.Button _btnAddMaterial = null!, _btnEditType = null!, _btnDeleteType = null!, _btnEditMaterial = null!, _btnDeleteMaterial = null!;
        private AntdUI.ColumnCollection _normalColumns = null!, _issueColumns = null!;

        public NewBaseDataPage()
        {
            InitializeComponent();
            _k = DeviceDpi / 96f;
            // 旧い表示（BasePage の見出し・保存ボタン・表）は使わない
            BuildPage();
        }

        /// <summary>
        /// 2026年12月24日 画面に入るたびに読み込む（顧客管理と同じ）。VisibleChanged は差し替えで入ったときに発生しないため、
        /// 最初に開いたときは読み込まれず、データが無いように見えていた。
        /// </summary>
        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            if (Parent != null) _ = RefreshIfChangedAsync();
        }

        private readonly RemoteFreshness _freshness = new(); // 2026年12月24日

        public override async Task RefreshIfChangedAsync()
        {
            if (await _freshness.NeedsReloadAsync()) await ReloadAsync();
        }

        private JwqitaService jwqitaService => ServiceFactory.GetInstance().CreateJwqitaService();

        private int S(float v) => WorkbenchTheme.Px(v, _k);

        /// <summary>予算で正しく選べない（直す必要がある）データ。単価が 0、または梁なのに幅の区分がない。</summary>
        private static bool HasIssue(JwMaterialData m) =>
            m.UnitPrice == 0 || (m.MaterialType == MaterialType.梁 && m.BeamWidth == null);

        private static string IssueText(JwMaterialData m)
        {
            var parts = new List<string>();
            if (m.UnitPrice == 0) parts.Add("単価未入力");
            if (m.MaterialType == MaterialType.梁 && m.BeamWidth == null) parts.Add("梁の幅未設定");
            return string.Join("・", parts);
        }

        // ───────── 組み立て ─────────

        private void BuildPage()
        {
            BackColor = PageBack;
            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = PageBack,
                Padding = new Padding(S(18), S(12), S(18), S(14)), AutoScroll = true,
            };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(58)));   // 見出し＋操作
            _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));       // 数字カード（2026年12月11日 非表示：行の高さ 0）
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));      // 種類の一覧／選んだ種類のデータ
            _root.Controls.Add(BuildHeader(), 0, 0);
            var kpis = BuildKpis(); kpis.Visible = false; // 2026年12月11日 数字カードの行は表示しない（値の更新処理はそのまま）
            _root.Controls.Add(kpis, 0, 1);
            _root.Controls.Add(BuildBody(), 0, 2);
            Controls.Add(_root);
            _root.BringToFront();
        }

        private Control BuildHeader()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            var title = new WLabel { Text = "データ管理", AutoSize = true, ForeColor = Ink, Font = new Font(FontName, 17f, FontStyle.Bold), Location = new Point(0, S(6)) };
            _subtitle = new WLabel
            {
                AutoSize = true, ForeColor = Muted, Font = new Font(FontName, 10f),
                Text = "左で種類を選ぶ → 右でデータを追加・編集　｜　ダブルクリック／Enter：編集　Delete：削除　Ctrl+N：追加",
            };
            panel.Controls.Add(title);
            panel.Controls.Add(_subtitle);

            // 画面全体の操作だけを置く（種類・データの操作は各一覧の見出しに置く）
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
            actions.Controls.Add(WorkbenchTheme.ActionButton("＋ 種類を追加", AntdUI.TTypeMini.Primary, () => { _ = RunAsync(AddTypeAsync); }, _k));
            // 2026年12月1日 穴の由来ごとの上・中・下（全体共通）
            // 2026年12月15日 ダイアログをやめ、「設定」画面の「穴の設定」へ移動する（Pages/SettingsPage.cs）
            actions.Controls.Add(WorkbenchTheme.ActionButton("穴の設定", AntdUI.TTypeMini.Default, () =>
                (FindForm() as IWorkbenchHost)?.ShowSettings(SettingsSection.HoleRules), _k, ghost: true));
            // 2026年12月10日 連結（BR8）取付点の位置（勝方・敗方の幅ごと）→ 同じく「設定」画面の「連結の設定」へ
            actions.Controls.Add(WorkbenchTheme.ActionButton("連結の設定", AntdUI.TTypeMini.Default, () =>
                (FindForm() as IWorkbenchHost)?.ShowSettings(SettingsSection.Lianjie), _k, ghost: true));
            actions.Controls.Add(WorkbenchTheme.ActionButton("更新", AntdUI.TTypeMini.Default, () => { _ = ReloadAsync(); }, _k, ghost: true));
            panel.Controls.Add(actions);

            panel.Layout += (s, e) =>
            {
                _subtitle.Location = new Point(title.Right + S(12), title.Bottom - _subtitle.Height - S(3));
                actions.Location = new Point(Math.Max(0, panel.ClientSize.Width - actions.Width), Math.Max(0, (panel.ClientSize.Height - actions.Height) / 2));
                _subtitle.Visible = _subtitle.Right + S(12) < actions.Left;
            };
            return panel;
        }

        private Control BuildKpis()
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0, S(4), 0, S(8)) };
            for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
            string[] titles = { "データの種類", "登録データ（全体）", "要確認（単価 0・梁の幅未設定）" };
            for (int i = 0; i < titles.Length; i++)
            {
                bool isIssue = i == 2;
                var card = WorkbenchTheme.Card(new Padding(i == 0 ? 0 : S(6), 0, i == 2 ? 0 : S(6), 0), isIssue ? () => _issueMode : null);
                var t = new WLabel { Text = titles[i], AutoSize = true, ForeColor = Muted, Location = new Point(S(14), S(10)), Font = new Font(FontName, 10f) };
                var v = new WLabel { Text = "-", AutoSize = true, ForeColor = Ink, Location = new Point(S(12), S(30)), Font = new Font(FontName, 22f, FontStyle.Bold) };
                var sub = new WLabel { Text = "", AutoSize = true, ForeColor = Muted, Font = new Font(FontName, 9f) };
                card.Controls.AddRange(new Control[] { t, v, sub });
                card.Layout += (s, e) => sub.Location = new Point(v.Right + S(4), v.Bottom - sub.Height - S(8));
                if (isIssue)
                {
                    // 押すと要確認のデータを一覧、もう一度押すと元の表示に戻す
                    void Toggle(object? s, EventArgs e) => SetIssueMode(!_issueMode);
                    foreach (Control c in new Control[] { card, t, v, sub })
                    {
                        c.Cursor = Cursors.Hand;
                        c.Click += Toggle;
                    }
                }
                _kpiValues[i] = v;
                _kpiSubs[i] = sub;
                _kpiCards[i] = card;
                grid.Controls.Add(card, i, 0);
            }
            return grid;
        }

        private Control BuildBody()
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, S(8)) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
            grid.Controls.Add(BuildTypeList(), 0, 0);
            grid.Controls.Add(BuildMaterialList(), 1, 0);
            return grid;
        }

        /// <summary>カードの見出し行（左に見出し、右にその一覧への操作ボタン）。</summary>
        private Panel CardBar(WLabel title, params AntdUI.Button[] buttons)
        {
            var bar = new Panel { Dock = DockStyle.Top, Height = S(46), BackColor = Color.White };
            title.Dock = DockStyle.Fill;
            title.AutoEllipsis = true;
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Right, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.White, Padding = new Padding(0, S(7), S(8), 0),
            };
            foreach (var b in buttons)
            {
                b.Height = S(32);
                b.Margin = new Padding(S(4), 0, 0, 0);
                b.Font = new Font(FontName, 9.5f);
                flow.Controls.Add(b);
            }
            bar.Controls.Add(title);
            bar.Controls.Add(flow);
            return bar;
        }

        private Control BuildTypeList()
        {
            var card = WorkbenchTheme.Card(new Padding(0, 0, S(6), 0));
            _typeTitle = WorkbenchTheme.SectionTitle("データの種類", _k);
            _btnEditType = WorkbenchTheme.ActionButton("編集", AntdUI.TTypeMini.Default, () => { if (_selected is { } t) _ = RunAsync(() => EditTypeAsync(t)); }, _k, ghost: true);
            _btnDeleteType = WorkbenchTheme.ActionButton("削除", AntdUI.TTypeMini.Error, () => { _ = RunAsync(DeleteTypeAsync); }, _k, ghost: true);
            var bar = CardBar(_typeTitle, _btnEditType, _btnDeleteType);

            _typeTable = new AntdUI.Table
            {
                Dock = DockStyle.Fill, Bordered = false, EmptyHeader = true,
                EmptyText = "データの種類が登録されていません。\r\n上の「＋ 種類を追加」から登録してください。",
                AutoSizeColumnsMode = AntdUI.ColumnsMode.Fill, Font = new Font(FontName, 10f),
            };
            _typeTable.Columns = new AntdUI.ColumnCollection
            {
                new AntdUI.Column("MaterialTypeName", "データの種類"),
                new AntdUI.Column("Category", "カテゴリー") { Width = "90", Align = AntdUI.ColumnAlign.Center },
                new AntdUI.Column("Count", "件数") { Width = "70", Align = AntdUI.ColumnAlign.Right },
                new AntdUI.Column("IssueCount", "要確認")
                {
                    Width = "70", Align = AntdUI.ColumnAlign.Center,
                    Render = (v, r, i) => r is TypeRow t && t.IssueCount > 0 ? new AntdUI.CellTag(t.IssueCount.ToString(), AntdUI.TTypeMini.Warn) : null,
                },
            };
            _typeTable.CellClick += (s, e) =>
            {
                if (e.Record is TypeRow t) SelectType(t);
            };
            _typeTable.CellDoubleClick += (s, e) =>
            {
                if (e.Record is TypeRow t) _ = RunAsync(() => EditTypeAsync(t));
            };

            // 表は Fill を先に、上端の見出しを後から（ワークベンチ・顧客管理と同じ積み方）
            card.Controls.Add(_typeTable);
            card.Controls.Add(bar);
            return card;
        }

        private Control BuildMaterialList()
        {
            var card = WorkbenchTheme.Card(new Padding(S(6), 0, 0, 0));
            _materialTitle = WorkbenchTheme.SectionTitle("データ", _k);
            _btnAddMaterial = WorkbenchTheme.ActionButton("＋ データを追加", AntdUI.TTypeMini.Primary, () => { _ = RunAsync(AddMaterialAsync); }, _k);
            _btnEditMaterial = WorkbenchTheme.ActionButton("編集", AntdUI.TTypeMini.Default, () => { if (_selectedMaterial is { } m) _ = RunAsync(() => EditMaterialAsync(m)); }, _k, ghost: true);
            _btnDeleteMaterial = WorkbenchTheme.ActionButton("削除", AntdUI.TTypeMini.Error, () => { _ = RunAsync(DeleteMaterialAsync); }, _k, ghost: true);
            var bar = CardBar(_materialTitle, _btnAddMaterial, _btnEditMaterial, _btnDeleteMaterial);

            var searchBar = new Panel { Dock = DockStyle.Top, Height = S(46), Padding = new Padding(S(10), S(4), S(10), S(6)) };
            _search = new AntdUI.Input
            {
                Dock = DockStyle.Fill, Font = new Font(FontName, 10f),
                PlaceholderText = "材料名称・仕様・識別子・摘要で検索（Ctrl+F、Esc で消去。空白で区切ると、すべて含むデータを表示）",
            };
            _search.TextChanged += (s, e) => RenderView(rebindTypes: false);
            _search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { _search.Text = ""; e.SuppressKeyPress = true; }
                else if ((e.KeyCode == Keys.Down || e.KeyCode == Keys.Enter) && _shownMaterials.Count > 0)
                {
                    SelectMaterial(_selectedMaterial != null && _shownMaterials.Contains(_selectedMaterial) ? _selectedMaterial : _shownMaterials[0]);
                    _materialTable.Focus();
                    e.SuppressKeyPress = true;
                }
            };
            searchBar.Controls.Add(_search);

            _materialTable = new AntdUI.Table
            {
                Dock = DockStyle.Fill, Bordered = false, EmptyHeader = true,
                AutoSizeColumnsMode = AntdUI.ColumnsMode.Fill, Font = new Font(FontName, 10f),
            };
            _normalColumns = MaterialColumns(withType: false);
            _issueColumns = MaterialColumns(withType: true);
            _materialTable.Columns = _normalColumns;
            _materialTable.CellClick += (s, e) =>
            {
                if (e.Record is JwMaterialData m) SelectMaterial(m);
            };
            _materialTable.CellDoubleClick += (s, e) =>
            {
                if (e.Record is JwMaterialData m) _ = RunAsync(() => EditMaterialAsync(m));
            };

            card.Controls.Add(_materialTable);
            card.Controls.Add(searchBar);
            card.Controls.Add(bar);
            return card;
        }

        private AntdUI.ColumnCollection MaterialColumns(bool withType)
        {
            var cols = new AntdUI.ColumnCollection();
            if (withType)
            {
                cols.Add(new AntdUI.Column("JwMaterialTypeDataId", "種類")
                {
                    Width = "110",
                    Render = (v, r, i) => r is JwMaterialData m ? TypeName(m.JwMaterialTypeDataId) : "",
                });
            }
            cols.Add(new AntdUI.Column("MaterialName", "材料名称"));
            cols.Add(new AntdUI.Column("MaterialParameter", "仕　様"));
            cols.Add(new AntdUI.Column("GeneralTitle", "識別子") { Width = "100" });
            cols.Add(new AntdUI.Column("BeamWidthText", "梁の幅") { Width = "80", Align = AntdUI.ColumnAlign.Center });
            cols.Add(new AntdUI.Column("UnitPrice", "単価") { Width = "90", Align = AntdUI.ColumnAlign.Right });
            cols.Add(new AntdUI.Column("UnitName", "単位") { Width = "60", Align = AntdUI.ColumnAlign.Center });
            cols.Add(new AntdUI.Column("Remark", "摘要"));
            cols.Add(new AntdUI.Column("Id", "確認")
            {
                Width = "120", Align = AntdUI.ColumnAlign.Center,
                Render = (v, r, i) => r is JwMaterialData m && HasIssue(m) ? new AntdUI.CellTag(IssueText(m), AntdUI.TTypeMini.Warn) : null,
            });
            return cols;
        }

        private string TypeName(string typeId) => _types.FirstOrDefault(t => t.Id == typeId)?.MaterialTypeName ?? "";

        // ───────── キーボード ─────────

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool onTypes = _typeTable.ContainsFocus;
            bool onMaterials = _materialTable.ContainsFocus;
            switch (keyData)
            {
                case Keys.Control | Keys.F:
                    _search.Focus();
                    _search.SelectAll();
                    return true;
                case Keys.Control | Keys.N:
                    _ = _selected != null && !_issueMode ? RunAsync(AddMaterialAsync) : RunAsync(AddTypeAsync);
                    return true;
                case Keys.F5:
                    _ = ReloadAsync();
                    return true;
                case Keys.Enter:
                case Keys.F2:
                    if (onMaterials && _selectedMaterial is { } m) { _ = RunAsync(() => EditMaterialAsync(m)); return true; }
                    if (onTypes && _selected is { } t) { _ = RunAsync(() => EditTypeAsync(t)); return true; }
                    break;
                case Keys.Delete:
                    if (onMaterials && _selectedMaterial != null) { _ = RunAsync(DeleteMaterialAsync); return true; }
                    if (onTypes && _selected != null) { _ = RunAsync(DeleteTypeAsync); return true; }
                    break;
                case Keys.Up:
                case Keys.Down:
                    int d = keyData == Keys.Up ? -1 : 1;
                    if (onMaterials && _shownMaterials.Count > 0)
                    {
                        int i = _selectedMaterial == null ? -1 : _shownMaterials.IndexOf(_selectedMaterial);
                        SelectMaterial(_shownMaterials[Math.Clamp(i < 0 ? 0 : i + d, 0, _shownMaterials.Count - 1)]);
                        return true;
                    }
                    if (onTypes && _types.Count > 0)
                    {
                        int i = _selected == null ? -1 : _types.IndexOf(_selected);
                        SelectType(_types[Math.Clamp(i < 0 ? 0 : i + d, 0, _types.Count - 1)]);
                        return true;
                    }
                    break;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ───────── 表示 ─────────

        /// <summary>種類とデータをすべて読み直す。選択中の種類・データは同じものを指し直す。</summary>
        private async Task ReloadAsync()
        {
            if (_loading) { _reloadAgain = true; return; }
            _loading = true;
            try
            {
                do
                {
                    _reloadAgain = false;
                    var types = await jwqitaService.GetJwMaterialTypeDatasAsync();
                    _materials = await jwqitaService.GetMaterialDataAsync();
                    _byType = _materials
                        .GroupBy(m => m.JwMaterialTypeDataId ?? "")
                        .ToDictionary(g => g.Key, g => g.OrderBy(m => m.MaterialName).ThenBy(m => m.MaterialParameter).ToList());
                    _types = types
                        .OrderBy(t => t.MaterialType).ThenBy(t => t.MaterialTypeName)
                        .Select(t =>
                        {
                            var list = MaterialsOf(t.Id);
                            return new TypeRow(t, list.Count, list.Count(HasIssue));
                        })
                        .ToList();

                    var typeId = _selected?.Id;
                    _selected = _types.FirstOrDefault(t => t.Id == typeId) ?? _types.FirstOrDefault(); // 開いたときは先頭を選ぶ
                    var mId = _selectedMaterial?.Id;
                    _selectedMaterial = mId == null ? null : _materials.FirstOrDefault(m => m.Id == mId);
                    RenderView(rebindTypes: true);
                } while (_reloadAgain);
            }
            catch (Exception ex)
            {
                AppLog.Error(ex, "データ管理の読み込みに失敗しました");
            }
            finally { _loading = false; }
        }

        private List<JwMaterialData> MaterialsOf(string typeId) =>
            _byType.TryGetValue(typeId, out var list) ? list : new List<JwMaterialData>();

        /// <summary>画面の表示を現在の状態にそろえる（読み取りのみ）。</summary>
        private void RenderView(bool rebindTypes)
        {
            int issues = _materials.Count(HasIssue);
            SetKpi(0, _types.Count, "種類", null);
            SetKpi(1, _materials.Count, "件", null);
            SetKpi(2, issues, issues > 0 ? (_issueMode ? "件（表示中・もう一度押すと戻る）" : "件（押すと一覧）") : "件", issues > 0 ? Orange : null);
            foreach (var c in _kpiCards) c.Invalidate();

            _typeTitle.Text = $"データの種類（{_types.Count}）";
            if (rebindTypes) _typeTable.DataSource = _types;
            if (_selected != null && _types.Contains(_selected)) _typeTable.SelectedIndex = _types.IndexOf(_selected) + 1;

            // 右の一覧：要確認の表示なら種類をまたいで、通常は選んだ種類のデータ
            var source = _issueMode
                ? _materials.Where(HasIssue).OrderBy(m => TypeName(m.JwMaterialTypeDataId)).ThenBy(m => m.MaterialName).ToList()
                : _selected == null ? new List<JwMaterialData>() : MaterialsOf(_selected.Id);
            var tokens = (_search.Text ?? "").Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            _shownMaterials = source
                .Where(m => tokens.All(t => $"{m.MaterialName} {m.MaterialParameter} {m.GeneralTitle} {m.Remark}".Contains(t, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (_issueMode)
            {
                _materialTitle.Text = $"要確認のデータ（{_shownMaterials.Count} 件）— ダブルクリックで修正";
                _materialTable.EmptyText = source.Count == 0 ? "要確認のデータはありません" : "条件に合うデータがありません";
            }
            else if (_selected == null)
            {
                _materialTitle.Text = "データ";
                _materialTable.EmptyText = "左の一覧からデータの種類を選んでください";
            }
            else
            {
                _materialTitle.Text = tokens.Length > 0
                    ? $"{_selected.MaterialTypeName}（{_shownMaterials.Count} / {source.Count} 件）"
                    : $"{_selected.MaterialTypeName}（{source.Count} 件）";
                _materialTable.EmptyText = source.Count == 0
                    ? "この種類にはまだデータがありません。\r\n「＋ データを追加」から登録してください。"
                    : "条件に合うデータがありません";
            }

            var cols = _issueMode ? _issueColumns : _normalColumns;
            if (!ReferenceEquals(_materialTable.Columns, cols)) _materialTable.Columns = cols;
            // 選んでいたデータが一覧から消えた（別の種類を選んだ・削除した・絞り込んだ）ら選択を外す
            if (_selectedMaterial != null && !_shownMaterials.Contains(_selectedMaterial)) _selectedMaterial = null;
            _materialTable.DataSource = _shownMaterials;
            if (_selectedMaterial != null) _materialTable.SelectedIndex = _shownMaterials.IndexOf(_selectedMaterial) + 1;

            UpdateButtons();
        }

        private void UpdateButtons()
        {
            _btnAddMaterial.Enabled = _selected != null && !_issueMode;
            _btnEditType.Enabled = _selected != null;
            _btnDeleteType.Enabled = _selected != null;
            _btnEditMaterial.Enabled = _selectedMaterial != null;
            _btnDeleteMaterial.Enabled = _selectedMaterial != null;
        }

        private void SetKpi(int i, int value, string unit, Color? color)
        {
            _kpiValues[i].Text = value.ToString();
            _kpiValues[i].ForeColor = color ?? Ink;
            _kpiSubs[i].Text = unit;
            _kpiCards[i].PerformLayout();
        }

        private void SetIssueMode(bool on)
        {
            _issueMode = on;
            _selectedMaterial = null;
            RenderView(rebindTypes: false);
        }

        /// <summary>種類を選ぶ（要確認の表示中なら、通常の表示に戻す）。</summary>
        private void SelectType(TypeRow t)
        {
            bool changed = !ReferenceEquals(_selected, t) || _issueMode;
            _selected = t;
            _issueMode = false;
            if (changed)
            {
                _selectedMaterial = null;
                _search.Text = ""; // TextChanged で表示し直す
            }
            RenderView(rebindTypes: false);
        }

        private void SelectMaterial(JwMaterialData m)
        {
            _selectedMaterial = m;
            int idx = _shownMaterials.IndexOf(m);
            if (idx >= 0 && _materialTable.SelectedIndex != idx + 1) _materialTable.SelectedIndex = idx + 1;
            UpdateButtons();
        }

        // ───────── 操作 ─────────

        /// <summary>操作の例外をメッセージにし、最後に一覧を読み直す。</summary>
        private async Task RunAsync(Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex)
            {
                AppLog.Error(ex, "データ管理の操作に失敗しました");
                UiMsg.ShowError(ex.Message);
            }
            await ReloadAsync();
        }

        private async Task AddTypeAsync()
        {
            var matype = JwExtend.CreateBindList<MaterialType>();
            var option = new AntdEditOption { AutoLabelWidth = true, Text = "データの種類を追加" };
            option.AddText("MaterialTypeName", "タイプ名", null, true);
            option.AddCombobox("MaterialType", "カテゴリー", matype, "Name", "Value", 0);

            var frm = new AntdEditForm(option);
            frm.Render();
            frm.CheckedData += (s, e) => CheckTypeForm(e, null);
            frm.ShowDialog();
            if (!frm.IsOK) return;

            var data = new JwMaterialTypeData
            {
                MaterialTypeName = Text2(frm, "MaterialTypeName"),
            };
            data.MaterialType = (MaterialType)(frm["MaterialType"]);
            await jwqitaService.AddJwMaterialTypeDataAsync(data);

            // 追加した種類を選ぶ。中身が空なので、続けてデータを追加するか確認する
            _issueMode = false;
            _search.Text = "";
            _selected = new TypeRow(data, 0, 0);
            _selectedMaterial = null;
            ShowSuccessTip($"データの種類「{data.MaterialTypeName}」を追加しました");
            if (UiMsg.ShowAsk($"続けて「{data.MaterialTypeName}」にデータを追加しますか？"))
                await AddMaterialAsync();
        }

        private async Task AddMaterialAsync()
        {
            var parent = _selected?.Data;
            if (parent == null)
            {
                ShowWarningTip("データの種類を選択してください");
                return;
            }

            var option = new AntdEditOption { AutoLabelWidth = true, Text = $"データを追加（{parent.MaterialTypeName}）" };
            option.AddText("MaterialName", "材料名称", null, true);
            option.AddText("MaterialParameter", "仕     様", null, true);
            option.AddText("GeneralTitle", "共通識別子", null, true);
            option.AddText("UnitName", "単位", null, true);
            option.AddDouble("UnitPrice", "単価", 0);
            option.AddDouble("NumParameter", "数値パラメータ", 0);
            option.AddText("Remark", "摘  要", null, true);
            bool isBeam = parent.MaterialType == MaterialType.梁;
            if (isBeam) AddBeamWidthEditor(option, BeamWidthType.W100);

            var frm = new AntdEditForm(option);
            frm.Render();
            frm.CheckedData += (s, e) => CheckMaterialForm(e, null);
            frm.ShowDialog();
            if (!frm.IsOK) return;

            var data = new JwMaterialData
            {
                MaterialName = Text2(frm, "MaterialName"),
                MaterialParameter = Text2(frm, "MaterialParameter"),
                GeneralTitle = Text2(frm, "GeneralTitle"),
                UnitName = Text2(frm, "UnitName"),
                UnitPrice = Convert.ToDecimal(frm["UnitPrice"]),
                NumParameter = Convert.ToDouble(frm["NumParameter"]),
                Remark = Text2(frm, "Remark"),
                MaterialType = parent.MaterialType,
                JwMaterialTypeDataId = parent.Id,
                BeamWidth = isBeam ? ReadBeamWidth(frm) : null,
            };
            await jwqitaService.AddJwMaterialDataAsync(data);
            _selectedMaterial = data; // 再読み込み後、追加したデータを選んだ状態にする
            ShowSuccessTip($"「{data.MaterialName}」を追加しました");
        }

        /// <summary>
        /// 2026年12月1日 梁のデータには幅の区分（100 / 200）を必ず記録する。予算作成時に、解析した梁の幅と同じ区分の型番だけを選べるようにするため。
        /// </summary>
        private static void AddBeamWidthEditor(AntdEditOption option, BeamWidthType value)
        {
            var widths = new[]
            {
                new BeamWidthItem("100mm（H-200x100 系）", (int)BeamWidthType.W100),
                new BeamWidthItem("200mm（H-200x200 系）", (int)BeamWidthType.W200),
            };
            option.AddCombobox("BeamWidth", "梁の幅", widths, nameof(BeamWidthItem.Name), nameof(BeamWidthItem.Value), (int)value);
        }

        private static BeamWidthType ReadBeamWidth(AntdEditForm frm) =>
            Convert.ToInt32(frm["BeamWidth"]) == (int)BeamWidthType.W200 ? BeamWidthType.W200 : BeamWidthType.W100;

        private sealed record BeamWidthItem(string Name, int Value);

        /// <summary>データの内容を編集する。種類（親）は変えない。</summary>
        private async Task EditMaterialAsync(JwMaterialData m)
        {
            var option = new AntdEditOption { AutoLabelWidth = true, Text = $"データを編集（{TypeName(m.JwMaterialTypeDataId)}）" };
            option.AddText("MaterialName", "材料名称", m.MaterialName, true);
            option.AddText("MaterialParameter", "仕     様", m.MaterialParameter, true);
            option.AddText("GeneralTitle", "共通識別子", m.GeneralTitle, true);
            option.AddText("UnitName", "単位", m.UnitName, true);
            option.AddDouble("UnitPrice", "単価", (double)m.UnitPrice);
            option.AddDouble("NumParameter", "数値パラメータ", m.NumParameter);
            option.AddText("Remark", "摘  要", m.Remark, true);
            bool isBeam = m.MaterialType == MaterialType.梁;
            if (isBeam) AddBeamWidthEditor(option, m.BeamWidth ?? BeamWidthType.W100);

            var frm = new AntdEditForm(option);
            frm.Render();
            string id = m.Id;
            frm.CheckedData += (s, e) => CheckMaterialForm(e, id);
            frm.ShowDialog();
            if (!frm.IsOK) return;

            m.MaterialName = Text2(frm, "MaterialName");
            m.MaterialParameter = Text2(frm, "MaterialParameter");
            m.GeneralTitle = Text2(frm, "GeneralTitle");
            m.UnitName = Text2(frm, "UnitName");
            m.UnitPrice = Convert.ToDecimal(frm["UnitPrice"]);
            m.NumParameter = Convert.ToDouble(frm["NumParameter"]);
            m.Remark = Text2(frm, "Remark");
            m.BeamWidth = isBeam ? ReadBeamWidth(frm) : null;
            await jwqitaService.UpdateJwMaterialDataAsync(m);
            ShowSuccessTip($"「{m.MaterialName}」を保存しました");
        }

        /// <summary>種類の名前・カテゴリーを編集する。</summary>
        private async Task EditTypeAsync(TypeRow row)
        {
            var t = row.Data;
            var matype = JwExtend.CreateBindList<MaterialType>();
            var option = new AntdEditOption { AutoLabelWidth = true, Text = "データの種類を編集" };
            option.AddText("MaterialTypeName", "タイプ名", t.MaterialTypeName, true);
            option.AddCombobox("MaterialType", "カテゴリー", matype, "Name", "Value", (int)t.MaterialType);

            var frm = new AntdEditForm(option);
            frm.Render();
            string id = t.Id;
            frm.CheckedData += (s, e) => CheckTypeForm(e, id);
            frm.ShowDialog();
            if (!frm.IsOK) return;

            var newType = (MaterialType)(frm["MaterialType"]);
            // カテゴリーを変えると、この種類のデータも同じカテゴリーになる（梁の幅の扱いも変わる）ので確認する
            if (newType != t.MaterialType && row.Count > 0 &&
                !UiMsg.ShowAsk($"カテゴリーを「{t.MaterialType}」から「{newType}」に変えると、この種類のデータ {row.Count} 件も「{newType}」になります。よろしいですか？"))
                return;

            await jwqitaService.UpdateJwMaterialTypeDataAsync(id, Text2(frm, "MaterialTypeName"), newType);
            ShowSuccessTip("データの種類を保存しました");
        }

        /// <summary>
        /// 選んだ種類を削除する（種類に含まれるデータも一緒に削除）。予算の明細で使われているデータがあれば削除しない。
        /// </summary>
        private async Task DeleteTypeAsync()
        {
            var row = _selected;
            if (row == null)
            {
                ShowWarningTip("データの種類を選択してください");
                return;
            }
            var t = row.Data;

            int used = await jwqitaService.CountBudgetUsesOfMaterialTypeAsync(t.Id);
            if (used > 0)
            {
                UiMsg.ShowWarning($"「{t.MaterialTypeName}」のデータは予算の明細で {used} 件使われているため削除できません。\n先に予算の明細を変更または削除してください。");
                return;
            }

            string extra = row.Count > 0 ? $"\nこの種類のデータ {row.Count} 件も一緒に削除されます。" : "";
            if (!UiMsg.ShowAsk($"データの種類「{t.MaterialTypeName}」を削除します。{extra}\nこの操作は元に戻せません。よろしいですか？")) return;

            bool ok = await jwqitaService.DeleteJwMaterialTypeDataAsync(t.Id);
            if (!ok) UiMsg.ShowWarning("予算で使われているため削除できませんでした。一覧を更新します。");
            else ShowSuccessTip($"データの種類「{t.MaterialTypeName}」を削除しました");
            _selected = null;
            _selectedMaterial = null;
        }

        /// <summary>選んだデータを削除する。予算の明細で使われているデータは削除しない。</summary>
        private async Task DeleteMaterialAsync()
        {
            var m = _selectedMaterial;
            if (m == null)
            {
                ShowWarningTip("削除するデータを選択してください");
                return;
            }

            int used = await jwqitaService.CountBudgetUsesOfMaterialAsync(m.Id);
            if (used > 0)
            {
                UiMsg.ShowWarning($"「{m.MaterialName}」は予算の明細で {used} 件使われているため削除できません。\n先に予算の明細を変更または削除してください。");
                return;
            }

            if (!UiMsg.ShowAsk($"データ「{m.MaterialName}（{m.MaterialParameter}）」を削除します。\nこの操作は元に戻せません。よろしいですか？")) return;

            bool ok = await jwqitaService.DeleteJwMaterialDataAsync(m.Id);
            if (!ok)
            {
                UiMsg.ShowWarning("予算で使われているため削除できませんでした。一覧を更新します。");
                return;
            }
            ShowSuccessTip($"「{m.MaterialName}」を削除しました");
            _selectedMaterial = null;
        }

        /// <summary>種類の追加・編集ダイアログの入力チェック。同じ名前の種類は登録させない（excludeId は編集中の種類）。</summary>
        private bool CheckTypeForm(AntdEditForm.EditFormEventArgs e, string? excludeId)
        {
            string name = Text2(e.Form, "MaterialTypeName");
            if (name.Length == 0)
            {
                e.Form.SetEditorFocus("MaterialTypeName");
                ShowWarningTip("タイプ名を空にすることはできません");
                return false;
            }

            var dup = _types.FirstOrDefault(t => t.Id != excludeId &&
                string.Equals(t.MaterialTypeName.Trim(), name, StringComparison.OrdinalIgnoreCase));
            if (dup != null)
            {
                e.Form.SetEditorFocus("MaterialTypeName");
                ShowWarningTip($"同じ名前のデータの種類が既にあります：{dup.MaterialTypeName}");
                return false;
            }
            return true;
        }

        /// <summary>データの追加・編集ダイアログの入力チェック。同じ材料名称・仕様は登録させない（excludeId は編集中のデータ）。</summary>
        private bool CheckMaterialForm(AntdEditForm.EditFormEventArgs e, string? excludeId)
        {
            string name = Text2(e.Form, "MaterialName");
            string param = Text2(e.Form, "MaterialParameter");
            if (name.Length == 0)
            {
                e.Form.SetEditorFocus("MaterialName");
                ShowWarningTip("材料名称を空にすることはできません");
                return false;
            }
            if (Convert.ToDouble(e.Form["UnitPrice"]) == 0)
            {
                e.Form.SetEditorFocus("UnitPrice");
                ShowWarningTip("単価をゼロにすることはできません");
                return false;
            }

            if (jwqitaService.GetMaterialData(t => t.MaterialName == name && t.MaterialParameter == param && t.Id != excludeId).Any())
            {
                e.Form.SetEditorFocus("MaterialName");
                ShowWarningTip($"同じ材料名称・仕様が既に存在します：{name}");
                return false;
            }
            return true;
        }

        private static string Text2(AntdEditForm form, string key) => (Convert.ToString(form[key]) ?? "").Trim();
    }
}
