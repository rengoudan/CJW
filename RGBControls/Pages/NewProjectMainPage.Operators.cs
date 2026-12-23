using JwCore;
using JwServices;
using RGBControls.Classes;
using RGBControls.Forms;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月24日 工事の作成者・最終更新、図面の取込者、操作履歴（SQL Server のときだけ列とメニューを足す。ローカルでは何も変わらない）。
    /// </summary>
    public partial class NewProjectMainPage
    {
        private const string OperationLogMenu = "操作履歴";
        private Dictionary<long, ProjectOperator> _projectOperators = new();
        private Dictionary<string, string> _floorCreators = new();

        private void AddOperatorColumns()
        {
            if (!DatabaseStartup.IsRemote) return;
            // Column のキーは表の中で重複できないので、ほかで使っていないプロパティ名を借りる
            int at = projectmaintable.Columns.Count - 1; // 「操作」の前
            projectmaintable.Columns.Insert(at, new AntdUI.Column("CreationTime", "作成者")
                { Render = (v, r, i) => r is JwProjectMainData m && _projectOperators.TryGetValue(m.Id, out var o) ? o.Creator : "" });
            projectmaintable.Columns.Insert(at + 1, new AntdUI.Column("SiteAddress", "最終更新")
                { Render = (v, r, i) => r is JwProjectMainData m && _projectOperators.TryGetValue(m.Id, out var o) && o.UpdatedTime is { } t ? $"{o.Updater} {t:MM/dd HH:mm}" : "" });
            table1.Columns.Insert(2, new AntdUI.Column("DefaultBeamXHName", "取込者")
                { Render = (v, r, i) => r is JwProjectSubData s && _floorCreators.TryGetValue(s.Id, out var name) ? name : "" });

            int menu = Array.FindIndex(mainmenulist, m => m is AntdUI.ContextMenuStripItemDivider);
            mainmenulist = mainmenulist.Take(menu).Append(new AntdUI.ContextMenuStripItem(OperationLogMenu, "")).Concat(mainmenulist.Skip(menu)).ToArray();
        }

        private async Task LoadOperatorsAsync()
        {
            if (!DatabaseStartup.IsRemote) return;
            try
            {
                _projectOperators = await OperationLogService.GetProjectOperatorsAsync();
                _floorCreators = await OperationLogService.GetFloorCreatorsAsync();
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "作成者を読み込めません"); // 一覧の表示は続ける
            }
        }

        private void ShowOperationLog()
        {
            if (_selectedMainData == null) return;
            using var f = new OperationLogForm(_selectedMainData);
            f.ShowDialog(FindForm());
        }
    }
}
