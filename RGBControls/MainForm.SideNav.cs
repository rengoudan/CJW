using RGBControls.Pages;

namespace RGBControls
{
    /// <summary>
    /// 2026年12月11日 左に縦のメニュー（ホーム・工事一覧・予算・顧客・データ・ログ）を置き、右に選んだ画面を表示する。
    /// 画面の切り替えは従来どおり ShowNav（ホームのカード入口から移動しても、メニューの選択がそれに合わせて動く）。
    /// 表示のみの変更で、解析・出力には関与しない。
    /// </summary>
    public partial class MainForm
    {
        private static readonly Color NavBack = Color.FromArgb(45, 55, 72);
        private static readonly Color NavFore = Color.FromArgb(203, 213, 225);
        private static readonly Color NavActiveBack = Color.FromArgb(64, 78, 100);
        private static readonly Color NavHoverBack = Color.FromArgb(55, 67, 87);

        private AntdUI.Menu? _navMenu;
        private bool _navSyncing;

        private void InstallSideNav()
        {
            float k = DeviceDpi / 96f;
            int Px(float v) => (int)Math.Round(v * k);

            var side = new Panel
            {
                Dock = DockStyle.Left, Width = Px(200), BackColor = NavBack,
                Padding = new Padding(Px(8), Px(12), Px(8), Px(12)),
            };

            _navMenu = new AntdUI.Menu
            {
                Dock = DockStyle.Fill, BackColor = NavBack, ForeColor = NavFore,
                ForeActive = Color.White, BackActive = NavActiveBack, BackHover = NavHoverBack,
                Font = new Font(Classes.WorkbenchTheme.FontName, 11f), Radius = 6,
            };
            AddNavItem(WorkbenchNav.Home, "ホーム", "HomeOutlined");
            AddNavItem(WorkbenchNav.Projects, Titles[WorkbenchNav.Projects], "ProjectOutlined");
            AddNavItem(WorkbenchNav.Budget, Titles[WorkbenchNav.Budget], "AccountBookOutlined");
            AddNavItem(WorkbenchNav.Customers, Titles[WorkbenchNav.Customers], "TeamOutlined");
            AddNavItem(WorkbenchNav.BaseData, Titles[WorkbenchNav.BaseData], "DatabaseOutlined");
            AddNavItem(WorkbenchNav.Logs, Titles[WorkbenchNav.Logs], "FileTextOutlined");
            _navMenu.SelectChanged += (s, e) =>
            {
                if (_navSyncing || e.Value?.Tag is not WorkbenchNav nav) return;
                ShowNav(nav);
            };

            // 幅はメニューの文字に合わせる（最長の項目＋アイコン＋余白）
            int textW = 0;
            foreach (AntdUI.MenuItem item in _navMenu.Items)
                textW = Math.Max(textW, TextRenderer.MeasureText(item.Text, _navMenu.Font).Width);
            int iconW = (int)Math.Round(_navMenu.Font.Height * 1.2);
            side.Width = side.Padding.Horizontal + Px(14) + iconW + Px(10) + textW + Px(18);

            side.Controls.Add(_navMenu);
            Controls.Add(side);
            // ドッキング順：左メニュー（窓の上端から下端まで）→ 顶部栏（右側の幅）→ 内容（残り）
            // 最後に追加したコントロールが最初にドッキングされるため、side は末尾のままにする

            // 左メニューで移動するので、顶部栏の「← ホーム」とログのボタンは使わない
            btnBack.Visible = false;
            btnLog.Visible = false;
        }

        private void AddNavItem(WorkbenchNav nav, string text, string icon)
            => _navMenu!.Items.Add(new AntdUI.MenuItem { Text = text, IconSvg = icon, Tag = nav });

        /// <summary>現在の画面に合わせてメニューの選択を移す（ShowNav から呼ぶ）。</summary>
        private void SyncSideNav(WorkbenchNav nav)
        {
            if (_navMenu == null) return;
            foreach (AntdUI.MenuItem item in _navMenu.Items)
            {
                if (item.Tag is WorkbenchNav n && n == nav)
                {
                    if (item.Select) return;
                    _navSyncing = true;
                    try { _navMenu.Select(item, false); }
                    finally { _navSyncing = false; }
                    return;
                }
            }
        }
    }
}
