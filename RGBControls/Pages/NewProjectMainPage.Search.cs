using JwCore;
using RGBControls.Classes;

namespace RGBControls.Pages
{
    /// <summary>2026年12月24日 工事一覧の検索（工事名・顧客名。空白で区切ると、すべて含む工事）。読み込み済みの一覧を絞るだけで、データベースは読まない。</summary>
    public partial class NewProjectMainPage
    {
        private AntdUI.Input _search = null!;
        private AntdUI.Button _emptyAction = null!;
        private List<JwProjectMainData> _loadedProjects = new();

        private void BuildSearch(System.Windows.Forms.Label title)
        {
            title.Height = S(50);
            _search = new AntdUI.Input
            {
                PlaceholderText = "工事名・顧客名で検索", Font = new Font(WorkbenchTheme.FontName, 10f), AllowClear = true,
                Size = new Size(S(320), S(38)),
            };
            _search.TextChanged += (s, e) => ShowSearchResult();
            _search.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { _search.Text = ""; e.SuppressKeyPress = true; } };
            title.Controls.Add(_search);
            _emptyAction = WorkbenchTheme.EmptyAction(projectmaintable, "＋ 工事を追加", () => { _ = AddProjectAsync(); }, _k);
            title.Layout += (s, e) => _search.Location = new Point(title.Width - _search.Width - S(10), (title.Height - _search.Height) / 2);
        }

        /// <summary>ReloadData から呼ぶ：読んだ一覧を控え、ホームからの絞り込みと検索を適用する。</summary>
        private List<JwProjectMainData> ApplySearch(List<JwProjectMainData> all)
        {
            _loadedProjects = all;
            var words = (_search.Text ?? "").Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            var shown = ApplyHomeFilter(all)
                .Where(m => words.All(w => $"{m.ProjectName} {m.CustomerName}".Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
            projectmaintable.EmptyText = all.Count == 0
                ? "工事がありません。工事を登録すると、設計図（.jww）を階ごとに取り込めます。"
                : "条件に合う工事がありません";
            _emptyAction.Visible = all.Count == 0;
            return shown;
        }

        private void ShowSearchResult()
        {
            var shown = ApplySearch(_loadedProjects);
            // 選択中の工事が残っていれば選んだまま、消えたら選択を外す（見えない工事を操作しないように）
            var selected = _selectedMainData;
            int row = 0;
            projectmaintable.SelectIndexChanged -= projectmaintable_SelectIndexChanged;
            try
            {
                jwProjectMainDataBindingSource.DataSource = shown;
                projectmaintable.DataSource = jwProjectMainDataBindingSource;
                if (selected != null) row = RowOf<JwProjectMainData>(projectmaintable, shown.Count, m => m.Id == selected.Id);
                projectmaintable.SelectedIndex = row;
            }
            finally { projectmaintable.SelectIndexChanged += projectmaintable_SelectIndexChanged; }
            HasSelectedRow = row > 0;
            if (row == 0)
            {
                _selectedMainData = null!;
                selectedsubData = null!;
                table1.DataSource = null;
            }
            UpdateExportBar();
        }
    }
}
