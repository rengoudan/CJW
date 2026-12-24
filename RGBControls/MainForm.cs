using JwShapeCommon;
using JwSharedConfig.Config;
using RGBControls.Classes;
using RGBControls.Forms;
using RGBControls.Pages;
using RGBJWMain.Pages;

namespace RGBControls
{
    /// <summary>
    /// 2026年12月3日 外壳を「顶部栏 + 内容 + 戻る」に変更。タブは使わず、ホームのカード入口から画面を開く。
    /// 画面は初めて開くときに作り、以後は保持する（AntdUI demo の Overview と同じ考え方）。
    /// 解析・出力の処理には関与しない。
    /// </summary>
    public partial class MainForm : AntdUI.Window, IWorkbenchHost
    {
        private static readonly Dictionary<WorkbenchNav, string> Titles = new()
        {
            [WorkbenchNav.Projects] = "工事一覧",
            [WorkbenchNav.Budget] = "予算管理",
            [WorkbenchNav.Customers] = "顧客管理",
            [WorkbenchNav.BaseData] = "データ管理",
            [WorkbenchNav.Logs] = "ログ",
            [WorkbenchNav.Settings] = "設定",
        };

        private readonly Dictionary<WorkbenchNav, Func<AppPage>> _factories = new();
        private readonly Dictionary<WorkbenchNav, AppPage> _pages = new();
        private EmptyPage? _home;
        private AppPage? _current;
        private const string AppTitle = "JW設計図の自動認識-予算を自動生成";

        public MainForm()
        {
            RGBControls.Classes.UiFont.Install(); // 2026年11月22日 画面フォントを Meiryo UI に統一（未インストールなら何もしない）
            RGBControls.Classes.UiTableTheme.Install(); // 2026年11月22日 表の配色を窓の配色（青テーマ）にそろえる
            RGBControls.Classes.UiButtonFit.Install(); // 2026年12月3日 表示スケール 125%/150% でもボタンの文字が切れない・消えないように
            RGBControls.Classes.AntdJapanese.Install(); // 2026年11月22日 AntdUI の組み込み文言（データなし・OK/キャンセル）を日本語に
            InitializeComponent();
            InstallExportRootButton(); // 2026年12月5日 出力フォルダ設定（MainForm.ExportRoot.cs）
            // 2026年12月15日 ライセンス情報のボタンは「設定」画面の「ライセンス・バージョン」へ移動（Pages/SettingsPage.Info.cs）
            InstallUpdateButton(); // 2026年12月13日 バージョン情報・アップデート（MainForm.Update.cs）
            InstallVerifyBanner(); // 2026年12月19日 検証モードの表示（MainForm.Verify.cs）
            InstallWarmup3D(); // 2026年12月22日 梁画面の 3D を前もって読み込む（MainForm.Warmup3D.cs）

            _factories[WorkbenchNav.Projects] = () => ProjectsPage;
            _factories[WorkbenchNav.Budget] = () => new JwBudgePage();
            _factories[WorkbenchNav.Customers] = () => new JwCustomerPage(this);
            _factories[WorkbenchNav.BaseData] = () => new NewBaseDataPage();
            _factories[WorkbenchNav.Logs] = () => new LogPage();
            _factories[WorkbenchNav.Settings] = () => new SettingsPage(); // 2026年12月15日 設定の画面（Pages/SettingsPage.cs）

            // 2026年11月24日 ワークベンチ（ホーム）は EmptyPage。工事一覧はホームの操作から使うため MainForm が保持する（MainForm.Workbench.cs）
            _home = new EmptyPage(this); // 左メニューとホームを載せるのは OnHandleCreated

            SettingsApplier.ApplyAll(); // 2026年12月15日 設定の反映を 1 か所に（Classes/SettingsApplier.cs）
        }

        /// <summary>
        /// 2026年12月24日 AntdUI の窓はハンドル作成時に中のコントロールを表示スケールで拡大する。左メニューとホームは
        /// 作成時に自分でスケールを反映しているので、その後に載せる（先に載せると 2 回拡大され、150% でカードやボタンが大きくなりすぎていた）。
        /// </summary>
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_navMenu != null) return;
            // 画面を差し替えるたびに上端のボタンへフォーカスが移り、枠が付いていた（Enter で設定が開いてしまう）
            foreach (Control c in pageHeader1.Controls) c.TabStop = false;
            InstallSideNav(); // 2026年12月11日 左メニュー＋右に画面（MainForm.SideNav.cs）
            ShowNav(WorkbenchNav.Home);
            ActiveControl = _navMenu; // 起動時に「＋ 工事を追加」へフォーカスの枠が付かないように
        }

        /// <summary>画面を切り替える。Home はホーム（毎回読み直す）。</summary>
        public void ShowNav(WorkbenchNav nav)
        {
            SyncSideNav(nav);
            if (nav == WorkbenchNav.Home)
            {
                SetContent(_home!, AppTitle, isHome: true);
                _ = _home!.RefreshHomeAsync();
                return;
            }
            if (!_pages.TryGetValue(nav, out var page))
            {
                page = _factories[nav]();
                _pages[nav] = page;
            }
            SetContent(page, AppTitle + "　／　" + Titles[nav], isHome: false);
            if (nav == WorkbenchNav.Projects && DatabaseStartup.IsRemote) _ = page.RefreshIfChangedAsync(); // 2026年12月24日 ほかの画面は表示時に自分で読む
        }

        private void SetContent(AppPage page, string title, bool isHome)
        {
            if (ReferenceEquals(page, _current))
            {
                pageHeader1.Text = title;
                return;
            }
            contentHost.SuspendLayout();
            contentHost.Controls.Clear(); // 画面は破棄せず、外して保持する
            page.Dock = DockStyle.Fill;
            contentHost.Controls.Add(page);
            contentHost.ResumeLayout();
            _current = page;
            pageHeader1.Text = title;
        }

        /// <summary>2026年12月15日 顶部栏の「設定」：「設定」画面の「出力」を開く（CSV 出力の設定はそこへ移動。保存は SettingsApplier.SaveCsv）。</summary>
        private void button1_Click(object sender, EventArgs e) => ShowSettings(SettingsSection.Output);

        /// <summary>2026年12月15日 「設定」画面を開き、指定の分類を表示する。</summary>
        public void ShowSettings(SettingsSection section)
        {
            ShowNav(WorkbenchNav.Settings);
            if (_pages.TryGetValue(WorkbenchNav.Settings, out var page) && page is SettingsPage settings)
                settings.ShowSection(section);
        }
    }
}
