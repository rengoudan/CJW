using JwCore;
using RGBControls.Classes;
using WLabel = System.Windows.Forms.Label;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月11日 工事一覧を顧客管理・予算管理と同じ見た目にそろえる（表示のみ。解析・出力には関与しない）。
    /// ・上段：見出し・［＋ 工事を追加］［アップロード］［更新］
    /// ・絞り込みの帯（ワークベンチ・顧客管理から来たときだけ。NewProjectMainPage.Workbench.cs）
    /// ・白いカード 2 段：工事一覧 ／ 選んだ工事の階一覧（出力ボタンの帯は NewProjectMainPage.ExportBar.cs）
    ///   階一覧は列が多く左右に並べると収まらないため、上下に並べる。
    /// </summary>
    public partial class NewProjectMainPage
    {
        private float _k = 1f;
        private TableLayoutPanel _root = null!;
        private WLabel _projectsTitle = null!, _floorsTitle = null!;

        private int S(float v) => WorkbenchTheme.Px(v, _k);

        private void BuildPage()
        {
            _k = DeviceDpi / 96f;
            BackColor = WorkbenchTheme.PageBack;
            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = WorkbenchTheme.PageBack,
                Padding = new Padding(S(18), S(12), S(18), S(14)),
            };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(58))); // 見出し＋操作
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // 絞り込みの帯（非表示なら高さ 0）
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));    // 工事一覧（残りすべて）
            _root.RowStyles.Add(new RowStyle(SizeType.Absolute, S(400))); // 階一覧（最大 5 行に合わせる：FitFloorsRow）
            _root.Controls.Add(BuildHeader(), 0, 0);

            var font = new Font(WorkbenchTheme.FontName, 10f);
            foreach (var t in new[] { projectmaintable, table1 })
            {
                t.Font = font;
                t.EmptyHeader = true;
            }

            // 表・出力ボタンの帯（Fill）を先に、上端の見出しを後から（顧客管理のカードと同じ積み方）
            var projects = WorkbenchTheme.Card(new Padding(0, 0, 0, S(6)));
            _projectsTitle = WorkbenchTheme.SectionTitle("工事一覧", _k);
            BuildSearch(_projectsTitle); // 2026年12月24日 NewProjectMainPage.Search.cs
            projects.Controls.Add(projectmaintable);
            projects.Controls.Add(_projectsTitle);
            _root.Controls.Add(projects, 0, 2);

            var floors = WorkbenchTheme.Card(new Padding(0, S(6), 0, S(8)));
            _floorsTitle = WorkbenchTheme.SectionTitle("階一覧", _k);
            floors.Controls.Add(panel3);
            floors.Controls.Add(_floorsTitle);
            _root.Controls.Add(floors, 0, 3);

            Controls.Add(_root);
            _root.BringToFront();
        }

        /// <summary>
        /// 2026年12月15日 階一覧は多くて 5 行なので、上下半分ずつだと階一覧に空白が残り、工事一覧が狭かった。
        /// 階一覧は「見出し＋出力ボタンの帯＋表の見出し行＋5 行」の高さにし、残りをすべて工事一覧に回す。
        /// 窓が低いときの階一覧は全体の半分まで。工事が少なくて場所が余れば、その分も階一覧に使う。
        /// InitExportBar の後に呼ぶ。
        /// </summary>
        private void SetupFloorsRowHeight()
        {
            _root.Resize += (s, e) => FitFloorsRow();
            var bar = panel3.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
            if (bar != null) bar.SizeChanged += (s, e) => FitFloorsRow(); // 狭い窓でボタンが折り返したとき
            FitFloorsRow();
        }

        private const int FloorRowsShown = 5;

        private void FitFloorsRow()
        {
            if (_root == null || _root.RowStyles.Count < 4) return;
            var bar = panel3.Controls.OfType<FlowLayoutPanel>().FirstOrDefault();
            int barH = bar?.Height ?? S(48);
            // AntdUI の行の高さ ≒ 文字の高さ＋上下の Gap
            int rowH = Math.Max(S(48), TextRenderer.MeasureText("階Ag", table1.Font).Height + 2 * S(table1.Gap ?? 12) + S(2)); // 状態のタグがある行は 48
            int tableH = rowH * (FloorRowsShown + 1) + S(12); // 見出し行＋5 行＋横スクロールバーの余裕
            var card = panel3.Parent;
            int cardExtra = card == null ? S(16) : card.Margin.Vertical + card.Padding.Vertical;
            int want = _floorsTitle.Height + barH + tableH + cardExtra;

            int avail = _root.ClientSize.Height - _root.Padding.Vertical - (int)_root.RowStyles[0].Height
                        - (_root.GetControlFromPosition(0, 1) is { Visible: true } band ? band.Height + band.Margin.Vertical : 0);
            // 2026年12月24日 工事が少なくて場所が余るときは、低い窓でも階一覧の行を優先する
            int projectsNeed = _projectsTitle.Height + rowH * (Math.Max(3, jwProjectMainDataBindingSource.Count) + 1) + S(16);
            if (avail > 0) want = Math.Min(want, Math.Max(avail / 2, avail - projectsNeed));
            if (Math.Abs(_root.RowStyles[3].Height - want) < 1) return;
            _root.RowStyles[3].Height = want;
            // 2026年12月24日 レイアウトの途中で呼ばれたときは変更が反映されないので、終わってからもう一度並べ直す
            if (IsHandleCreated) BeginInvoke((Action)(() => { if (!_root.IsDisposed) _root.PerformLayout(); }));
        }

        private Control BuildHeader()
        {
            var panel = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            var title = new WLabel { Text = "工事一覧", AutoSize = true, ForeColor = WorkbenchTheme.Ink, Font = new Font(WorkbenchTheme.FontName, 17f, FontStyle.Bold), Location = new Point(0, S(6)) };
            var subtitle = new WLabel
            {
                AutoSize = true, ForeColor = WorkbenchTheme.Muted, Font = new Font(WorkbenchTheme.FontName, 10f),
                Text = "工事を追加 → 工事を選んでアップロード → 階ごとに出力　｜　右クリック：その他の操作",
            };
            panel.Controls.Add(title);
            panel.Controls.Add(subtitle);

            var actions = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent };
            actions.Controls.Add(WorkbenchTheme.ActionButton("＋ 工事を追加", AntdUI.TTypeMini.Primary, () => button1_Click(this, EventArgs.Empty), _k));
            var upload = WorkbenchTheme.ActionButton("アップロード", AntdUI.TTypeMini.Default, () => button2_Click(this, EventArgs.Empty), _k);
            upload.IconSvg = "UploadOutlined";
            actions.Controls.Add(upload);
            actions.Controls.Add(WorkbenchTheme.ActionButton("更新", AntdUI.TTypeMini.Default, () => { _ = ReloadData(); }, _k, ghost: true));
            panel.Controls.Add(actions);
            // アイコン付きボタンの幅は後から決まるため、幅が変わったら右端にそろえ直す
            actions.SizeChanged += (s, e) => panel.PerformLayout();

            panel.Layout += (s, e) =>
            {
                subtitle.Location = new Point(title.Right + S(12), title.Bottom - subtitle.Height - S(3));
                actions.Location = new Point(Math.Max(0, panel.ClientSize.Width - actions.Width - S(10)), 0); // 顧客管理のボタンと同じ位置
                // 操作ボタンと重なるときは説明を隠す（狭い画面）
                subtitle.Visible = subtitle.Right + S(12) < actions.Left;
            };
            return panel;
        }

        /// <summary>カードの見出し（件数・選んだ工事の名前）を表の内容に合わせる。</summary>
        private void UpdateCardTitles()
        {
            FitFloorsRow(); // 工事の件数で高さの配分が変わる
            _projectsTitle.Text = $"工事一覧（{jwProjectMainDataBindingSource.Count} 件）";
            _floorsTitle.Text = table1.DataSource is List<JwProjectSubData> floors && _selectedMainData != null
                ? $"階一覧：{_selectedMainData.ProjectName}（{floors.Count} 件）" + FloorBeamLengthText(floors) // 2026年12月21日
                : "階一覧";
        }
    }
}
