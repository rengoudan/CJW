using System.Text;
using JwCore;
using JwShapeCommon;
using RGBControls.Classes;
using RGBControls.Forms;
using Kind = RGBControls.Forms.BatchExportForm.Kind;

namespace RGBControls.Pages
{
    /// <summary>
    /// 2026年11月22日 工事の「一括出力」：選んだ種類・階を、1 回選んだフォルダへまとめて出力する。
    /// 各ファイルは単階の出力と同じ処理（SaveSubBeamsTo などに分けた原来的处理）で書くので、内容は同じ。
    /// 違いは：出力先を 1 回だけ選ぶ・フォルダを消さない（同名ファイルのみ上書き）・最後に結果をまとめて表示。
    /// 2026年12月5日 出力先は工事の作業フォルダ（未設定なら従来どおり選んだフォルダ\工事名）。
    /// 中は単階の出力と同じ「階\jww｜csv」。同名ファイルがあれば開始前にまとめて確認（上書き／スキップ／中止）。
    /// </summary>
    public partial class NewProjectMainPage
    {
        private async Task BatchExportAsync()
        {
            if (_selectedMainData == null) return;
            if (!LicenseGate.Require(JwLicense.Features.Batch)) return; // 2026年12月8日 ライセンス
            var main = _selectedMainData;
            await JwProjectMainService.LoadSubDataAsync(main);
            if (main.JwProjectSubDatas.Count == 0)
            {
                UiMsg.ShowWarning("この工事には取り込み済みの階がありません。");
                return;
            }

            List<Kind> kinds;
            List<JwProjectSubData> floors;
            string projectFolder;
            var work = ProjectWorkFolder.Resolve(FindForm(), main);
            using (var dlg = new BatchExportForm(main, main.JwProjectSubDatas, work))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                kinds = dlg.SelectedKinds;
                floors = dlg.SelectedFloors;
                projectFolder = dlg.ProjectFolder;
            }
            if (kinds.Contains(Kind.Csv) && !LicenseGate.Require(JwLicense.Features.Csv)) return; // 2026年12月8日 ライセンス

            // 同名ファイル（梁図はフォルダ）の確認
            var conflicts = (from sub in floors from kind in kinds
                             let target = TargetOf(kind, sub, projectFolder)
                             where kind == Kind.BeamJw ? ProjectWorkFolder.HasFiles(target) : File.Exists(target)
                             select (sub, kind)).ToHashSet();
            bool skipExisting = false;
            if (conflicts.Count > 0)
            {
                var list = string.Join("\n", conflicts.Take(15).Select(c => $"・{c.sub.FloorName}　{KindName(c.kind)}"))
                         + (conflicts.Count > 15 ? $"\n…ほか {conflicts.Count - 15} 件" : "");
                var r = MessageBox.Show(this, $"出力済みのファイルが {conflicts.Count} 件あります。\n{list}\n\n「はい」：上書きする　「いいえ」：既存はスキップ　「キャンセル」：中止",
                    "上書きの確認", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (r == DialogResult.Cancel) return;
                skipExisting = r == DialogResult.No;
            }

            var log = new StringBuilder();
            int ok = 0, skipped = 0, failed = 0;
            var csvDone = new List<JwProjectSubData>();

            await Progress(async () =>
            {
                Directory.CreateDirectory(projectFolder);
                foreach (var sub in floors)
                {
                    await JwProjectMainService.LoadSubCollectionAsync(sub);
                    foreach (var bd in sub.JwBeamDatas)
                        await JwProjectMainService.LoadBeamCollectionAsync(bd);

                    foreach (var kind in kinds)
                    {
                        string name = KindName(kind);
                        if (skipExisting && conflicts.Contains((sub, kind)))
                        {
                            skipped++; log.AppendLine($"－ {sub.FloorName}　{name}：既存のためスキップ");
                            continue;
                        }
                        try
                        {
                            string? skip = await ExportOneAsync(kind, sub, projectFolder, csvDone);
                            if (skip == null) { ok++; log.AppendLine($"○ {sub.FloorName}　{name}"); }
                            else { skipped++; log.AppendLine($"－ {sub.FloorName}　{name}：{skip}"); }
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            log.AppendLine($"✗ {sub.FloorName}　{name}：{ex.Message}");
                            JwLogging.AppLog.Error(ex, "一括出力に失敗 {Project}/{Floor} {Kind}", main.ProjectName, sub.FloorName, kind);
                        }
                    }
                }
            });

            foreach (var sub in csvDone) await CsvExportRecorder.RecordAsync(sub); // 状態列「CSV出力済」
            RefreshFloorLinks();

            JwLogging.AppLog.Info("一括出力 {Project}: 成功 {Ok}・スキップ {Skip}・失敗 {Fail} → {Folder}", main.ProjectName, ok, skipped, failed, projectFolder);
            string summary = $"出力先：{projectFolder}\n成功 {ok} 件・スキップ {skipped} 件・失敗 {failed} 件\n\n{log}";
            var icon = failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information;
            if (MessageBox.Show(this, summary + "\n出力先のフォルダを開きますか？", "一括出力の結果", MessageBoxButtons.YesNo, icon) == DialogResult.Yes)
                ProjectWorkFolder.OpenFolder(projectFolder);
        }

        private static string KindName(Kind kind) => BatchExportForm.Kinds.First(x => x.Kind == kind).Name;

        /// <summary>出力先（梁図はフォルダ、それ以外はファイル）。</summary>
        private static string TargetOf(Kind kind, JwProjectSubData sub, string projectFolder) => kind switch
        {
            Kind.BeamJw => ProjectWorkFolder.BeamDir(projectFolder, sub.FloorName),
            Kind.BanzukeTop => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.TopFileName(sub)),
            Kind.BanzukeBottom => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.BottomFileName(sub)),
            Kind.Brace => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.BraceFileName(sub)),
            _ => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Csv), ProjectWorkFolder.CsvFileName(sub)),
        };

        /// <summary>1 階・1 種類を出力する。スキップしたときはその理由、出力したら null。</summary>
        private async Task<string?> ExportOneAsync(Kind kind, JwProjectSubData sub, string projectFolder, List<JwProjectSubData> csvDone)
        {
            string target = TargetOf(kind, sub, projectFolder);
            string dir = kind == Kind.BeamJw ? target : Path.GetDirectoryName(target)!;
            switch (kind)
            {
                case Kind.BeamJw:
                    // 上書きは開始前に確認済み。古い梁図が残らないよう梁図フォルダを入れ替える
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    await WriteBeamJwwsAsync(sub, dir);
                    return null;
                case Kind.BanzukeTop:
                    await SaveSubTopCanvasTo(sub, dir);
                    return null;
                case Kind.BanzukeBottom:
                    await SaveSubBottomCanvasTo(sub, dir);
                    return null;
                case Kind.Brace:
                    if (sub.JwLianjieDatas.Count == 0) return "ブレースデータがありません"; // 単階の出力と同じ判定
                    await SaveSubCanvasLinesTo(sub, dir);
                    return null;
                case Kind.Csv:
                    if (sub.JwBeamDatas.Count == 0) return "梁がありません";
                    var canvas = sub.DataToCanvas();
                    if (canvas == null || canvas.Beams.Count == 0) return "梁がありません";
                    var csv = canvas.ToProcessCsv();
                    if (string.IsNullOrEmpty(csv)) return "CSV の内容がありません";
                    Directory.CreateDirectory(dir);
                    WriteCsvFile(target, csv);
                    csvDone.Add(sub);
                    return null;
                default:
                    return "未対応";
            }
        }
    }
}
