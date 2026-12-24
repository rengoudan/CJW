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
            };
            // メニューの余白はこの内側のパネルで取る（上端のロゴは左右いっぱいに置くため）
            var menuHost = new Panel
            {
                Dock = DockStyle.Fill, BackColor = NavBack,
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
            AddNavItem(WorkbenchNav.Settings, Titles[WorkbenchNav.Settings], "SettingOutlined"); // 2026年12月15日 設定の画面（Pages/SettingsPage.cs）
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
            side.Width = menuHost.Padding.Horizontal + Px(14) + iconW + Px(10) + textW + Px(18);

            menuHost.Controls.Add(_navMenu);
            side.Controls.Add(menuHost);
            // 2026年12月24日 メニューの下端：ログイン中の利用者・使用中のデータベース・バージョン（Directory.Build.props の Version）。
            // 後から追加したものほど下に並ぶ
            if (Classes.LoginStartup.CurrentUser is { } user)
                side.Controls.Add(NavFooter("利用者：" + (user.DisplayName.Length > 0 ? user.DisplayName : user.Account), $"{user.DisplayName}（{user.Account}）", Px(26)));
            side.Controls.Add(Classes.DatabaseStartup.IsRemote
                ? NavFooter("DB：サーバー", Classes.DatabaseStartup.Description, Px(26))
                : NavFooter("DB：この PC", null, Px(26)));
            side.Controls.Add(NavFooter("バージョン " + typeof(MainForm).Assembly.GetName().Version?.ToString(3), null, Px(34)));
            side.Controls.Add(BuildNavLogo(side.Width, Px(8), Px(8))); // 後から追加した Top が先に配置される
            Controls.Add(side);
            // ドッキング順：左メニュー（窓の上端から下端まで）→ 顶部栏（右側の幅）→ 内容（残り）
            // 最後に追加したコントロールが最初にドッキングされるため、side は末尾のままにする

            // 左メニューで移動するので、顶部栏の「← ホーム」とログのボタンは使わない
            btnBack.Visible = false;
            btnLog.Visible = false;
        }

        private Control NavFooter(string text, string? tip, int height)
        {
            var label = new System.Windows.Forms.Label
            {
                Dock = DockStyle.Bottom, Height = height, AutoSize = false, AutoEllipsis = true, UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding((int)Math.Round(DeviceDpi / 96f * 20), 0, 4, 0), Text = text,
                Font = new Font(Classes.WorkbenchTheme.FontName, 9f), ForeColor = NavFore, BackColor = NavBack,
            };
            if (tip != null) (_navTip ??= new AntdUI.TooltipComponent()).SetTip(label, tip);
            return label;
        }

        private AntdUI.TooltipComponent? _navTip;

        /// <summary>
        /// 左メニュー上端の会社ロゴ（Assets/CompanyLogo.png、背景は透明）。
        /// 文字が黒で濃い色のメニューの上では読めないため、白い帯の上に置く。幅に合わせて縦横比を保って縮小・拡大する。
        /// </summary>
        private static Control BuildNavLogo(int width, int padX, int padY)
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("RGBControls.CompanyLogo.png")!;
            using var source = Image.FromStream(stream);
            var logo = new Bitmap(source); // ストリームを閉じても使えるようにコピーする
            int HeightFor(int w) => (int)Math.Round(Math.Max(0, w - padX * 2) * (double)logo.Height / logo.Width) + padY * 2;
            var band = new Panel { Dock = DockStyle.Top, Height = HeightFor(width), BackColor = Color.White };
            band.Paint += (s, e) =>
            {
                float scale = Math.Min((band.Width - padX * 2f) / logo.Width, (band.Height - padY * 2f) / logo.Height);
                if (scale <= 0) return;
                float w = logo.Width * scale, h = logo.Height * scale;
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                e.Graphics.DrawImage(logo, new RectangleF((band.Width - w) / 2f, (band.Height - h) / 2f, w, h));
            };
            // 窓の自動スケールで帯の大きさが後から変わるので、実際の幅に高さを合わせ直す
            band.Resize += (s, e) =>
            {
                int h = HeightFor(band.Width);
                if (band.Height != h) band.Height = h;
                band.Invalidate();
            };
            band.Disposed += (s, e) => logo.Dispose();
            return band;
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
