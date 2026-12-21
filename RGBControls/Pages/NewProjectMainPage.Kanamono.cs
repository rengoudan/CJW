using JwCore;
using JwShapeCommon;
using RGBControls.Classes;
using Kind = RGBControls.Classes.ProjectWorkFolder.Kind;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年12月21日 金物伏図 JW 出力（梁の伏図に B／BG 金物を赤で配置。描き方は JwCanvas.Kanamono.cs）。
    /// 出力先の決め方はブレース施工図と同じ（作業フォルダがあれば 階\jww、無ければフォルダを選ぶ）。
    /// </summary>
    public partial class NewProjectMainPage
    {
        private async Task SaveSubKanamono(JwProjectSubData data)
        {
            var dir = await ResolveFloorDirAsync(data, Kind.Jww, ProjectWorkFolder.KanamonoFileName(data));
            if (dir == "") return; // 上書きしない
            if (dir != null) { await SaveSubKanamonoTo(data, dir); AfterFloorExport(dir); return; }
            var dialog = new FolderBrowserDialog { Description = "" };
            if (ExportFolders.Show(dialog, ExportFolders.Kanamono) == DialogResult.OK)
            {
                await SaveSubKanamonoTo(data, dialog.SelectedPath);
            }
        }

        /// <summary>フォルダへ金物伏図を書き出す（一括出力と共用）。</summary>
        private async Task SaveSubKanamonoTo(JwProjectSubData data, string folder)
        {
            Directory.CreateDirectory(folder);
            await JwProjectMainService.LoadSubCollectionAsync(data);
            foreach (var bd in data.JwBeamDatas)
            {
                await JwProjectMainService.LoadBeamCollectionAsync(bd);
            }
            JwCanvas jwCanvas = data.DataToCanvas();
            // 中心の補助線（BindDrawOtherEvent）は描かない：金物を見やすくするため
            var lst = jwCanvas.DrawKanamonoToJww();
            using var a = new JwwHelper.JwwWriter();
            a.InitHeader(string.Format("template{0}.jww", data.Biaochi));
            foreach (var s in lst)
            {
                a.AddData(s);
            }
            a.Write(Path.Combine(folder, ProjectWorkFolder.KanamonoFileName(data)));
        }
    }
}
