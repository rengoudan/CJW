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
        private Task BatchExportAsync() =>
            ExportProjectAsync("一括出力", JwLicense.Features.Batch, (main, work) => new BatchExportForm(main, main.JwProjectSubDatas, work));

        /// <summary>2026年12月11日 工事の梁製造CSV だけを出力（専用の画面。出力の処理は一括出力と同じ）。</summary>
        private Task ProjectCsvExportAsync() =>
            ExportProjectAsync("CSV出力", JwLicense.Features.Csv, (main, work) => new CsvExportForm(main, main.JwProjectSubDatas, work));

        /// <param name="title">画面・結果・ログに出す名前。</param>
        /// <param name="feature">必要なライセンスの機能。</param>
        /// <param name="createForm">指定画面を作る（工事, 作業フォルダ）。</param>
        private async Task ExportProjectAsync(string title, string feature, Func<JwProjectMainData, string?, BatchExportForm> createForm)
        {
            if (_selectedMainData == null) return;
            if (!LicenseGate.Require(feature)) return; // 2026年12月8日 ライセンス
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
            bool csvSingle, csvContinue;
            var work = ProjectWorkFolder.Resolve(FindForm(), main);
            using (var dlg = createForm(main, work))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                kinds = dlg.SelectedKinds;
                floors = dlg.SelectedFloors; // 2026年12月10日 勾选的顺序
                projectFolder = dlg.ProjectFolder;
                csvSingle = dlg.CsvSingleFile;
                csvContinue = dlg.CsvContinueNumbering;
            }
            if (feature != JwLicense.Features.Csv && kinds.Contains(Kind.Csv) && !LicenseGate.Require(JwLicense.Features.Csv)) return; // 2026年12月8日 ライセンス

            // 2026年12月10日 CSV を 1 つのファイルにまとめるときは、階ごとの CSV は出さず、最後にまとめて書く
            var floorKinds = csvSingle ? kinds.Where(x => x != Kind.Csv).ToList() : kinds;
            string singleCsvPath = SingleCsvPath(main, projectFolder);

            // 同名ファイル（梁図はフォルダ）の確認
            var conflicts = (from sub in floors from kind in floorKinds
                             let target = TargetOf(kind, sub, projectFolder)
                             where kind == Kind.BeamJw ? ProjectWorkFolder.HasFiles(target) : File.Exists(target)
                             select (sub, kind)).ToHashSet();
            bool singleConflict = csvSingle && File.Exists(singleCsvPath);
            bool skipExisting = false;
            if (conflicts.Count > 0 || singleConflict)
            {
                var items = conflicts.Select(c => $"・{c.sub.FloorName}　{KindName(c.kind)}").ToList();
                if (singleConflict) items.Insert(0, $"・{KindName(Kind.Csv)}（まとめたファイル）{Path.GetFileName(singleCsvPath)}");
                var list = string.Join("\n", items.Take(15)) + (items.Count > 15 ? $"\n…ほか {items.Count - 15} 件" : "");
                var r = MessageBox.Show(this, $"出力済みのファイルが {items.Count} 件あります。\n{list}\n\n「はい」：上書きする　「いいえ」：既存はスキップ　「キャンセル」：中止",
                    "上書きの確認", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (r == DialogResult.Cancel) return;
                skipExisting = r == DialogResult.No;
            }

            var log = new StringBuilder();
            int ok = 0, skipped = 0, failed = 0;
            var csvDone = new List<JwProjectSubData>();
            // 2026年12月10日 CSV の連番：まとめる／続ける場合は階をまたいで累計（実際に出力した階だけ数える）
            var csvSeq = new CsvSequence { Continue = csvSingle || csvContinue };
            var singleCsv = new StringBuilder();
            var singleFloors = new List<JwProjectSubData>();

            await Progress(async () =>
            {
                Directory.CreateDirectory(projectFolder);
                foreach (var sub in floors)
                {
                    await JwProjectMainService.LoadSubCollectionAsync(sub);
                    foreach (var bd in sub.JwBeamDatas)
                        await JwProjectMainService.LoadBeamCollectionAsync(bd);

                    // 2026年12月10日 まとめる：この階の梁ブロックを足していく（ファイル頭は最初の 1 回だけ）
                    if (csvSingle && !(skipExisting && singleConflict))
                    {
                        try
                        {
                            var canvas = sub.JwBeamDatas.Count == 0 ? null : sub.DataToCanvas();
                            int from = csvSeq.Next;
                            var part = canvas == null || canvas.Beams.Count == 0 ? ""
                                : canvas.ToProcessCsv(from, singleCsv.Length == 0, out csvSeq.Next);
                            if (csvSeq.Next > from)
                            {
                                singleCsv.Append(part);
                                singleFloors.Add(sub);
                                log.AppendLine($"○ {sub.FloorName}　{KindName(Kind.Csv)}（まとめ）{from:D4}～{csvSeq.Next - 1:D4}");
                            }
                            else { skipped++; log.AppendLine($"－ {sub.FloorName}　{KindName(Kind.Csv)}：CSV の内容がありません"); }
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            log.AppendLine($"✗ {sub.FloorName}　{KindName(Kind.Csv)}：{ExportErrorText(sub, ex)}");
                            JwLogging.AppLog.Error(ex, "{Title}（CSV まとめ）に失敗 {Project}/{Floor}", title, main.ProjectName, sub.FloorName);
                        }
                    }

                    foreach (var kind in floorKinds)
                    {
                        string name = KindName(kind);
                        if (skipExisting && conflicts.Contains((sub, kind)))
                        {
                            skipped++; log.AppendLine($"－ {sub.FloorName}　{name}：既存のためスキップ");
                            continue;
                        }
                        try
                        {
                            int seqFrom = csvSeq.Next;
                            string? skip = await ExportOneAsync(kind, sub, projectFolder, csvDone, csvSeq);
                            string range = kind == Kind.Csv && csvSeq.Continue && csvSeq.Next > seqFrom ? $"　{seqFrom:D4}～{csvSeq.Next - 1:D4}" : "";
                            if (skip == null) { ok++; log.AppendLine($"○ {sub.FloorName}　{name}{range}"); }
                            else { skipped++; log.AppendLine($"－ {sub.FloorName}　{name}：{skip}"); }
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            log.AppendLine($"✗ {sub.FloorName}　{name}：{ExportErrorText(sub, ex)}");
                            JwLogging.AppLog.Error(ex, "{Title}に失敗 {Project}/{Floor} {Kind}", title, main.ProjectName, sub.FloorName, kind);
                        }
                    }
                }

                // 2026年12月10日 まとめた CSV を書く
                if (csvSingle)
                {
                    if (skipExisting && singleConflict)
                    {
                        skipped++; log.AppendLine($"－ {KindName(Kind.Csv)}（まとめ）：既存のためスキップ");
                    }
                    else if (singleFloors.Count > 0)
                    {
                        try
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(singleCsvPath)!);
                            WriteCsvFile(singleCsvPath, singleCsv.ToString());
                            csvDone.AddRange(singleFloors);
                            ok++; log.AppendLine($"○ {KindName(Kind.Csv)}（まとめ）{Path.GetFileName(singleCsvPath)}　{singleFloors.Count} 階・0001～{csvSeq.Next - 1:D4}");
                        }
                        catch (Exception ex)
                        {
                            failed++;
                            log.AppendLine($"✗ {KindName(Kind.Csv)}（まとめ）：{ex.Message}");
                            JwLogging.AppLog.Error(ex, "{Title}（CSV まとめ）の書き込みに失敗 {Project}", title, main.ProjectName);
                        }
                    }
                }
            });

            foreach (var sub in csvDone) await CsvExportRecorder.RecordAsync(sub); // 状態列「CSV出力済」
            RefreshFloorLinks();

            JwLogging.AppLog.Info("{Title} {Project}: 成功 {Ok}・スキップ {Skip}・失敗 {Fail} → {Folder}", title, main.ProjectName, ok, skipped, failed, projectFolder);
            string summary = $"出力先：{projectFolder}\n成功 {ok} 件・スキップ {skipped} 件・失敗 {failed} 件\n\n{log}";
            var icon = failed > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information;
            if (MessageBox.Show(this, summary + "\n出力先のフォルダを開きますか？", title + "の結果", MessageBoxButtons.YesNo, icon) == DialogResult.Yes)
                ProjectWorkFolder.OpenFolder(projectFolder);
        }

        /// <summary>2026年12月11日 失敗の理由。梁の中心点・連結の元の端点を保存していなかった頃に解析した階は図に戻せない（NullReferenceException）ので、対処がわかる文にする。</summary>
        private static string ExportErrorText(JwProjectSubData sub, Exception ex) =>
            ex is NullReferenceException
            && (sub.JwBeamDatas.Any(b => b.CenterPoint == null) || sub.JwLianjieDatas.Any(l => l.StartOriginal == null || l.EndOriginal == null))
                ? "古いバージョンで解析したデータのため出力できません（図面を取り込み直してください）"
                : ex.Message;

        private static string KindName(Kind kind) => BatchExportForm.Kinds.First(x => x.Kind == kind).Name;

        /// <summary>出力先（梁図はフォルダ、それ以外はファイル）。</summary>
        private static string TargetOf(Kind kind, JwProjectSubData sub, string projectFolder) => kind switch
        {
            Kind.BeamJw => ProjectWorkFolder.BeamDir(projectFolder, sub.FloorName),
            Kind.BanzukeTop => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.TopFileName(sub)),
            Kind.BanzukeBottom => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.BottomFileName(sub)),
            Kind.Brace => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.BraceFileName(sub)),
            Kind.Kanamono => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Jww), ProjectWorkFolder.KanamonoFileName(sub)),
            _ => Path.Combine(ProjectWorkFolder.FloorDir(projectFolder, sub.FloorName, ProjectWorkFolder.Kind.Csv), ProjectWorkFolder.CsvFileName(sub)),
        };

        /// <summary>1 階・1 種類を出力する。スキップしたときはその理由、出力したら null。</summary>
        /// <summary>
        /// 2026年12月10日 一括出力の CSV 連番。Continue のときは階をまたいで Next を引き継ぐ（実際に出力した階の分だけ進む）。
        /// Continue でなければ階ごとに 0001 から（従来どおり）。
        /// </summary>
        private sealed class CsvSequence
        {
            public bool Continue;
            public int Next = 1;
        }

        /// <summary>2026年12月10日 複数階を 1 つにまとめた CSV：工事フォルダ\csv\{工事名}-3015-2.csv</summary>
        private static string SingleCsvPath(JwProjectMainData main, string projectFolder) =>
            Path.Combine(projectFolder, ProjectWorkFolder.KindFolderName(ProjectWorkFolder.Kind.Csv),
                         $"{ProjectWorkFolder.SafeName(main.ProjectName ?? "")}-3015-2.csv");

        private async Task<string?> ExportOneAsync(Kind kind, JwProjectSubData sub, string projectFolder, List<JwProjectSubData> csvDone, CsvSequence csvSeq)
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
                case Kind.Kanamono:
                    if (sub.JwBeamDatas.Count == 0) return "梁がありません";
                    await SaveSubKanamonoTo(sub, dir);
                    return null;
                case Kind.Csv:
                    if (sub.JwBeamDatas.Count == 0) return "梁がありません";
                    var canvas = sub.DataToCanvas();
                    if (canvas == null || canvas.Beams.Count == 0) return "梁がありません";
                    // 2026年12月10日 連番を続けるときは前の階の続きから（実際に書いたときだけ進める）
                    int start = csvSeq.Continue ? csvSeq.Next : 1;
                    var csv = canvas.ToProcessCsv(start, true, out int next);
                    if (string.IsNullOrEmpty(csv) || next == start) return "CSV の内容がありません";
                    Directory.CreateDirectory(dir);
                    WriteCsvFile(target, csv);
                    if (csvSeq.Continue) csvSeq.Next = next;
                    csvDone.Add(sub);
                    return null;
                default:
                    return "未対応";
            }
        }
    }
}
