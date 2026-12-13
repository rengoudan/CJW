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
            //InstallDatabaseButton(); // 2026年11月24日 データベース設定（MainForm.Database.cs）
            InstallExportRootButton(); // 2026年12月5日 出力フォルダ設定（MainForm.ExportRoot.cs）
            InstallLicenseButton(); // 2026年12月8日 ライセンス情報（MainForm.License.cs）
            InstallUpdateButton(); // 2026年12月13日 バージョン情報・アップデート（MainForm.Update.cs）
            InstallSideNav(); // 2026年12月11日 左メニュー＋右に画面（MainForm.SideNav.cs）

            _factories[WorkbenchNav.Projects] = () => ProjectsPage;
            _factories[WorkbenchNav.Budget] = () => new JwBudgePage();
            _factories[WorkbenchNav.Customers] = () => new JwCustomerPage(this);
            _factories[WorkbenchNav.BaseData] = () => new NewBaseDataPage();
            _factories[WorkbenchNav.Logs] = () => new LogPage();

            // 2026年11月24日 ワークベンチ（ホーム）は EmptyPage。工事一覧はホームの操作から使うため MainForm が保持する（MainForm.Workbench.cs）
            _home = new EmptyPage(this);
            ShowNav(WorkbenchNav.Home);

            var config = AppConfigManager.Current;
            JwFileConsts.CsvHxJianju = config.Csv.Hxjianju;
            JwFileConsts.CsvHxNum = config.Csv.Hxnum;
            JwFileConsts.CsvZxJianju = config.Csv.Zxjianju;
            JwFileConsts.CsvZxNum = config.Csv.Zxnum;
            JwFileConsts.EllipseDiameter = config.Csv.Kongjing;
            JwFileConsts.CsvYTiaozheng = config.Csv.Ytiaozheng;
            JwFileConsts.CsvAllowDecimal = config.Csv.AllowDecimal; // 2026年12月1日
            JwFileConsts.ExcludeDegenerateRectangles = config.Parse.ExcludeDegenerateRectangles;
            RGBControls.Classes.HoleRuleConfig.ApplyFromConfig(); // 2026年12月1日 穴の由来ごとの上・中・下
            RGBControls.Classes.LianjieOffsetConfig.ApplyFromConfig(); // 2026年12月10日 連結（BR8）取付点の位置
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

        private void button1_Click(object sender, EventArgs e)
        {
            var settingsForm = new CsvSettings(this);
            if (AntdUI.Modal.open(this, AntdUI.Localization.Get("Setting", "設定"), settingsForm) == DialogResult.OK)
            {
                JwFileConsts.CsvHxJianju = settingsForm.Hxjianju;
                JwFileConsts.CsvHxNum = settingsForm.Hxnum;
                JwFileConsts.CsvZxJianju = settingsForm.Zxjianju;
                JwFileConsts.CsvZxNum = settingsForm.Zxnum;
                JwFileConsts.EllipseDiameter = settingsForm.Kongjing;
                JwFileConsts.CsvYTiaozheng = settingsForm.Ytiaozheng;
                JwFileConsts.CsvAllowDecimal = settingsForm.AllowDecimal;
                var config = AppConfigManager.Current;

                config.Csv.Hxnum = JwFileConsts.CsvHxNum;
                config.Csv.Hxjianju = JwFileConsts.CsvHxJianju;
                config.Csv.Zxjianju = JwFileConsts.CsvZxJianju;
                config.Csv.Zxnum = JwFileConsts.CsvZxNum;
                config.Csv.Kongjing = JwFileConsts.EllipseDiameter;
                config.Csv.Ytiaozheng = JwFileConsts.CsvYTiaozheng;
                config.Csv.AllowDecimal = JwFileConsts.CsvAllowDecimal;
                //config.Database.TimeoutSeconds = 60;
                AppConfigManager.Save();
                Refresh();
            }
        }
    }
}
