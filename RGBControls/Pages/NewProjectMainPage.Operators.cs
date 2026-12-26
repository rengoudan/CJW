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

        /// <summary>一覧の状態列・作成者・取込者。別々の接続で同時に読む（待ち時間は 1 回分で済み、画面も止まらない）。</summary>
        private async Task LoadRemoteListInfoAsync()
        {
            await _freshness.NeedsReloadAsync(); // これから読む内容がいつの状態かを覚える
            var checks = Task.Run(async () =>
            {
                using var db = ServiceFactory.GetInstance().CreateContext();
                return await new JwProjectMainService(db).GetFloorChecksAsync();
            });
            var projects = Task.Run(OperationLogService.GetProjectOperatorsAsync);
            var floors = Task.Run(OperationLogService.GetFloorCreatorsAsync);
            try
            {
                await Task.WhenAll(checks, projects, floors);
                _floorChecks = checks.Result.ToDictionary(c => c.SubId);
                _projectOperators = projects.Result;
                _floorCreators = floors.Result;
            }
            catch (Exception ex)
            {
                _freshness.Reset();
                JwLogging.AppLog.Warn(ex, "工事一覧の状態・作成者を読み込めません"); // 一覧の表示は続ける
            }
        }

        private readonly RemoteFreshness _freshness = new();
        private int _reloads;

        /// <summary>ほかの利用者の変更があれば一覧を読み直す（SQL Server だけ。選択中の階は選び直す）。</summary>
        public override async Task RefreshIfChangedAsync()
        {
            int before = _reloads;
            if (!DatabaseStartup.IsRemote || before == 0) return; // 最初の表示は Load で読む
            if (!await _freshness.NeedsReloadAsync() || _reloads != before) return; // 確認している間に読み直した
            long? project = _selectedMainData?.Id;
            string? floor = selectedsubData?.Id;
            await ReloadData();
            if (_selectedMainData?.Id != project) return; // 読んでいる間に、別の工事を選んだ

            // 行が増減すると行番号がずれるので、番号ではなく中身で選び直す
            projectmaintable.SelectIndexChanged -= projectmaintable_SelectIndexChanged; // 階の一覧は ReloadData が読んだ
            try { projectmaintable.SelectedIndex = RowOf<JwProjectMainData>(projectmaintable, jwProjectMainDataBindingSource.Count, m => m.Id == project); }
            finally { projectmaintable.SelectIndexChanged += projectmaintable_SelectIndexChanged; }

            int row = floor == null ? 0 : RowOf<JwProjectSubData>(table1, (table1.DataSource as List<JwProjectSubData>)?.Count ?? 0, s => s.Id == floor);
            if (row == 0) selectedsubData = null!; // ほかの利用者が削除した
            table1.SelectedIndex = row;
            UpdateExportBar();
        }

        /// <summary>条件に合う行の番号（1 から。無ければ 0 = 選択なし）。</summary>
        private static int RowOf<T>(AntdUI.Table table, int count, Func<T, bool> match) where T : class
        {
            for (int i = 0; i < count; i++)
                if (table[i]?.record is T r && match(r)) return i + 1;
            return 0;
        }

        private void ShowOperationLog()
        {
            if (_selectedMainData == null) return;
            using var card = RGBControls.Controls.DrillWaitCard.Show(this, "操作履歴を開いています…", "履歴を読み込み中");
            using var f = new OperationLogForm(_selectedMainData);
            card.CloseWhenReady(f, f.DataLoaded);
            f.ShowDialog(FindForm());
        }
    }
}
