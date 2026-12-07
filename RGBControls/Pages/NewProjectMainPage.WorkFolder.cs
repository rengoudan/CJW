using AntdUI;
using JwCore;
using RGBControls.Classes;
using Kind = RGBControls.Classes.ProjectWorkFolder.Kind;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月5日 工事の作業フォルダ（Classes/ProjectWorkFolder.cs）。
    /// ・工事の右クリック：作業フォルダを開く／設定／既定に戻す
    /// ・階一覧の「出力先」列：JWW・CSV・Excel のリンクで、その階の出力をエクスプローラーで表示
    /// ・階の出力：作業フォルダがあれば「作業フォルダ\階\種類」へ（無ければ従来どおりフォルダを選ぶ）
    /// </summary>
    public partial class NewProjectMainPage
    {
        private const string WorkFolderOpenMenu = "作業フォルダを開く";
        private const string WorkFolderSetMenu = "作業フォルダを設定…";
        private const string WorkFolderResetMenu = "作業フォルダを既定に戻す";

        private bool _floorLinksHooked;

        #region 工事の右クリック

        private bool HandleWorkFolderMenu(string text)
        {
            var main = _selectedMainData;
            if (main == null) return false;
            switch (text)
            {
                case WorkFolderOpenMenu:
                    {
                        var folder = ProjectWorkFolder.Resolve(FindForm(), main);
                        if (folder != null) ProjectWorkFolder.OpenFolder(folder);
                        return true;
                    }
                case WorkFolderSetMenu:
                    {
                        using var d = new System.Windows.Forms.FolderBrowserDialog { Description = $"「{main.ProjectName}」の作業フォルダを選択してください", UseDescriptionForTitle = true };
                        var cur = ProjectWorkFolder.Peek(main);
                        if (cur != null && Directory.Exists(cur)) d.SelectedPath = cur;
                        if (d.ShowDialog(FindForm()) != DialogResult.OK) return true;
                        ProjectWorkFolder.SetStored(main.Id, d.SelectedPath);
                        RefreshFloorLinks();
                        this.SuccessModal($"作業フォルダを設定しました：{d.SelectedPath}\n（出力済みのファイルは移動しません）");
                        return true;
                    }
                case WorkFolderResetMenu:
                    {
                        var def = ProjectWorkFolder.DefaultFor(main.ProjectName);
                        var msg = def == null
                            ? "作業フォルダの設定を外しますか？（出力フォルダが未設定のため、初回出力時に決めます）"
                            : $"作業フォルダを既定に戻しますか？\n{def}\n（出力済みのファイルは移動しません）";
                        if (AntdUI.Modal.open(FindForm(), "確認", msg) != DialogResult.OK) return true;
                        ProjectWorkFolder.SetStored(main.Id, def);
                        RefreshFloorLinks();
                        return true;
                    }
            }
            return false;
        }

        #endregion

        #region 工事一覧の「操作」列（工事の種類別の出力フォルダを開く）

        private bool _projectLinksHooked;

        private object? RenderProjectLinks(object? value, object record, int rowIndex)
        {
            HookProjectLinks();
            if (record is not JwProjectMainData main) return null;
            var work = ProjectWorkFolder.Peek(main);
            return FloorLinks.Select(l =>
            {
                bool has = work != null && ProjectWorkFolder.HasKindFiles(work, l.Kind);
                return new CellLink(l.Id, l.Text)
                {
                    Enabled = has,
                    Tooltip = has ? "出力先を開く" : "まだ出力されていません",
                };
            }).ToArray();
        }

        private void HookProjectLinks()
        {
            if (_projectLinksHooked) return;
            _projectLinksHooked = true;
            projectmaintable.CellButtonClick += (s, e) =>
            {
                if (e.Record is not JwProjectMainData main) return;
                var link = FloorLinks.FirstOrDefault(l => l.Id == e.Btn.Id);
                if (link.Id == null) return;
                var work = ProjectWorkFolder.Peek(main);
                if (work == null || !ProjectWorkFolder.HasKindFiles(work, link.Kind))
                {
                    UiMsg.ShowWarning("まだ出力されていません");
                    return;
                }
                ProjectWorkFolder.RevealProject(work, link.Kind);
            };
        }

        #endregion

        #region 階一覧の「出力先」リンク

        private static readonly (string Id, string Text, Kind Kind)[] FloorLinks =
        {
            ("jww", "JWW", Kind.Jww), ("csv", "CSV", Kind.Csv), ("excel", "Excel", Kind.Excel),
        };

        private object? RenderFloorLinks(object? value, object record, int rowIndex)
        {
            HookFloorLinks();
            if (record is not JwProjectSubData sub) return null;
            var work = ProjectWorkFolder.Peek(MainOf(sub));
            return FloorLinks.Select(l =>
            {
                bool has = work != null && ProjectWorkFolder.HasFiles(ProjectWorkFolder.FloorDir(work, sub.FloorName, l.Kind));
                return new CellLink(l.Id, l.Text)
                {
                    Enabled = has,
                    Tooltip = has ? "出力先を開く" : "まだ出力されていません",
                };
            }).ToArray();
        }

        private void HookFloorLinks()
        {
            if (_floorLinksHooked) return;
            _floorLinksHooked = true;
            table1.CellButtonClick += (s, e) =>
            {
                if (e.Record is not JwProjectSubData sub) return;
                var link = FloorLinks.FirstOrDefault(l => l.Id == e.Btn.Id);
                if (link.Id == null) return;
                var work = ProjectWorkFolder.Peek(MainOf(sub));
                var dir = work == null ? null : ProjectWorkFolder.FloorDir(work, sub.FloorName, link.Kind);
                if (dir == null || !ProjectWorkFolder.HasFiles(dir))
                {
                    UiMsg.ShowWarning("まだ出力されていません");
                    return;
                }
                ProjectWorkFolder.Reveal(dir);
            };
        }

        /// <summary>出力後にリンクの有効・無効を更新する（表を再バインドし、選択を保つ）。</summary>
        private void RefreshFloorLinks()
        {
            var ds = table1.DataSource;
            if (ds == null) return;
            int sel = table1.SelectedIndex;
            table1.DataSource = null;
            table1.DataSource = ds;
            if (sel > 0) table1.SelectedIndex = sel;
        }

        private JwProjectMainData? MainOf(JwProjectSubData sub) =>
            _selectedMainData != null && _selectedMainData.Id == sub.JwProjectMainDataId ? _selectedMainData : sub.JwProjectMainData;

        #endregion

        #region 出力先を決める

        /// <summary>階の工事の作業フォルダ（出力フォルダ未設定で設定しなかったら null → 従来どおり選ぶ）。</summary>
        private async Task<string?> ResolveWorkFolderAsync(JwProjectSubData sub)
        {
            var main = MainOf(sub) ?? await JwProjectMainService.GetByIdAsync(sub.JwProjectMainDataId);
            return ProjectWorkFolder.Resolve(FindForm(), main);
        }

        /// <summary>
        /// 1 ファイルの出力先フォルダ「作業フォルダ\階\種類」（作成済み）。
        /// null：作業フォルダなし（従来どおり選ぶ）、""：同名ファイルの上書きを断った。
        /// </summary>
        private async Task<string?> ResolveFloorDirAsync(JwProjectSubData sub, Kind kind, string fileName)
        {
            var work = await ResolveWorkFolderAsync(sub);
            if (work == null) return null;
            var dir = ProjectWorkFolder.FloorDir(work, sub.FloorName, kind);
            if (!ProjectWorkFolder.ConfirmOverwrite(FindForm(), Path.Combine(dir, fileName))) return "";
            Directory.CreateDirectory(dir);
            return dir;
        }

        private void AfterFloorExport(string dir)
        {
            RefreshFloorLinks();
            this.SuccessModal("出力しました：" + dir);
        }

        #endregion
    }
}
