using RGBControls.Pages;

namespace RGBControls
{
    /// <summary>
    /// 2026年11月24日 ワークベンチ（ホーム）から工事一覧の操作・画面移動を呼べるようにする。
    /// 2026年12月3日 画面移動はカード入口と「戻る」で行う（タブは使わない）。
    /// </summary>
    public partial class MainForm : IWorkbenchHost
    {
        private NewProjectMainPage? _projectsPage;

        /// <summary>工事一覧（初めて使うときに作る）。</summary>
        private NewProjectMainPage ProjectsPage => _projectsPage ??= new NewProjectMainPage(this);

        public async Task ShowProjectsAsync(IEnumerable<long>? ids, string? label)
        {
            ShowNav(WorkbenchNav.Projects);
            await ProjectsPage.SetHomeFilterAsync(ids, label);
        }

        public Task AddProjectAsync(long? customerId = null) => ProjectsPage.AddProjectFromHomeAsync(customerId);
        public Task ImportAsync(long mainId) => ProjectsPage.ImportFromHomeAsync(mainId);
        public Task OpenNeedCheckAsync(string subId) => ProjectsPage.OpenNeedCheckFromHomeAsync(subId);
        public Task ExportCsvAsync(string subId) => ProjectsPage.ExportCsvFromHomeAsync(subId);
        public Task BeamStatsAsync(long mainId) => ProjectsPage.BeamStatsFromHomeAsync(mainId);
        public Task BatchExportAsync(long mainId) => ProjectsPage.BatchExportFromHomeAsync(mainId);
    }
}
