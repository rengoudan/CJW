using JwShapeCommon;
using JwSharedConfig.Config;
using RGBControls.Classes;
using RGBControls.Forms;
using RGBControls.Pages;
using RGBJWMain.Pages;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace RGBControls
{
    /// <summary>
    /// 2026年12月2日 外壳を AntdUI に統一。上部のメニュー（AntdUI.Menu）で切り替え、
    /// 内容は AntdUI.Tabs（タブ見出しは非表示）に各ページを載せる。
    /// SunnyUI の UITabControl / UINavBar の代わり（表示のみ。解析・出力には関与しない）。
    /// </summary>
    public partial class MainForm : AntdUI.Window, IAppFrame
    {
        private readonly List<AppPage> _pages = new();
        private readonly List<AppPage> _navPages = new();
        private readonly Dictionary<AppPage, AntdUI.MenuItem> _navItemByPage = new();
        private readonly Dictionary<AntdUI.MenuItem, AppPage> _pageByNavItem = new();
        private AppPage? selectedPage;
        private bool _syncing;

        public MainForm()
        {
            RGBControls.Classes.UiFont.Install(); // 2026年11月22日 画面フォントを Meiryo UI に統一（未インストールなら何もしない）
            RGBControls.Classes.UiTableTheme.Install(); // 2026年11月22日 表の配色を窓の配色（青テーマ）にそろえる
            RGBControls.Classes.AntdJapanese.Install(); // 2026年11月22日 AntdUI の組み込み文言（データなし・OK/キャンセル）を日本語に
            InitializeComponent();
            //InstallDatabaseButton(); // 2026年11月24日 データベース設定（MainForm.Database.cs）
            int pageIndex = 1000;

            // 2026年11月24日 ワークベンチ（ホーム）から工事一覧の操作を呼べるよう、工事一覧のページを先に作って渡す（MainForm.Workbench.cs）
            _projectsPage = new NewProjectMainPage(this);
            AddNavPage(new EmptyPage(this), ++pageIndex);
            AddNavPage(_projectsPage, ++pageIndex);
            AddNavPage(new JwBudgePage(), ++pageIndex);
            AddNavPage(new JwCustomerPage(), ++pageIndex);
            AddNavPage(new NewBaseDataPage(), ++pageIndex);
            AddNavPage(new LogPage(), ++pageIndex);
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

            if (_navPages.Count > 0) ShowPageAt(_pages.IndexOf(_navPages[0]));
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

        /// <summary>ページを外壳に載せる（上部メニューには出さない）。</summary>
        public AppPage AddPage(AppPage page, int pageIndex)
        {
            page.PageIndex = pageIndex;
            return AddPage(page);
        }

        public AppPage AddPage(AppPage page, Guid pageGuid)
        {
            page.PageGuid = pageGuid;
            return AddPage(page);
        }

        public AppPage AddPage(AppPage page)
        {
            page.Dock = DockStyle.Fill;
            page.Frame = this;
            var tab = new AntdUI.TabPage { Name = "page" + _pages.Count };
            tab.Controls.Add(page);
            pageTabs.Pages.Add(tab);
            _pages.Add(page);
            return page;
        }

        /// <summary>ページを上部メニューにも登録する（ワークベンチの ShowNav と並びは登録順）。</summary>
        private void AddNavPage(AppPage page, int pageIndex)
        {
            AddPage(page, pageIndex);
            string text = string.IsNullOrEmpty(page.Text) ? "Page " + pageIndex : page.Text;
            var item = new AntdUI.MenuItem(text);
            navMenu.Items.Add(item);
            _navPages.Add(page);
            _navItemByPage[page] = item;
            _pageByNavItem[item] = page;
        }

        /// <summary>ワークベンチ等から、上部メニューの n 番目を選ぶ。</summary>
        public void SelectNavItem(int navIndex)
        {
            if (navIndex < 0 || navIndex >= _navPages.Count) return;
            ShowPageAt(_pages.IndexOf(_navPages[navIndex]));
        }

        private void OnNavChanged(AntdUI.MenuItem? item)
        {
            if (_syncing || item == null) return;
            if (_pageByNavItem.TryGetValue(item, out var page)) ShowPageAt(_pages.IndexOf(page));
        }

        private void OnPageTabChanged()
        {
            if (_syncing) return;
            int i = pageTabs.SelectedIndex;
            if (i >= 0 && i < _pages.Count) ShowPageAt(i);
        }

        private void ShowPageAt(int i)
        {
            if (i < 0 || i >= _pages.Count) return;
            _syncing = true;
            try
            {
                pageTabs.SelectedIndex = i;
                selectedPage = _pages[i];
                if (_navItemByPage.TryGetValue(_pages[i], out var item)) navMenu.Select(item, false);
            }
            finally
            {
                _syncing = false;
            }
        }

        public bool SelectPage(int pageIndex)
        {
            int i = _pages.FindIndex(p => p.PageIndex == pageIndex);
            if (i < 0) return false;
            ShowPageAt(i);
            return true;
        }

        public bool SelectPage(Guid pageGuid)
        {
            int i = _pages.FindIndex(p => p.PageGuid == pageGuid);
            if (i < 0) return false;
            ShowPageAt(i);
            return true;
        }

        public AppPage? GetPage(int pageIndex) => _pages.Find(p => p.PageIndex == pageIndex);

        public AppPage? GetPage(Guid pageGuid) => _pages.Find(p => p.PageGuid == pageGuid);

        public AppPage? SelectedPage => selectedPage;
    }
}
