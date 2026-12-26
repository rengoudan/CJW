using System.Text;
using JwCore;
using JwServices;
using RGBJWMain.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年11月22日 図面の取り込みの流れ（工事一覧の「アップロード」と作業台の両方から使う）。
    /// 2026年11月29日 1 ファイルの流れ：「開いたらすぐ解析（FileParseForm）→ 図と見比べ、必要なら再解析 → 保存」。
    ///   ・解析設定は自動で決める（顧客設定があればそれ、無ければ図面から推定。FileParseForm.AutoImport.cs / AutoParseSettings）。
    ///   ・階名は解析画面のツールバーで直せる（材料＝梁の型番は予算作成時に選ぶ）。保存時に、使った解析設定を顧客設定として保存する。
    ///   （以前の「取り込み確認」画面と、解析前の解析設定画面は通らない）
    ///   ・複数ファイルを順に取り込める。残りの階数を超える場合は始める前に知らせる。最後に結果をまとめて表示。
    /// </summary>
    internal static class FloorImportFlow
    {
        public enum Result { Saved, Cancelled, Failed }

        /// <summary>
        /// 2026年12月10日 取り込み前の確認：土台梁符号が登録済み（または「土台梁符号なし（確認済み）」）か。
        /// 未登録なら知らせて登録画面を開き、登録できたときだけ true（取り込みを続ける）。
        /// </summary>
        public static async Task<bool> EnsureDodaiBeamCodesAsync(IWin32Window owner, JwProjectMainData main)
        {
            var service = ServiceFactory.GetInstance().CreateJwProjectMainService();
            if ((await service.GetDodaiStatusAsync(main.Id)).CanImport) return true;
            if (!UiMsg.ShowAsk($"工事 {main.ProjectName} は土台梁符号が未登録です。" + Environment.NewLine
                               + "建方図面を取り込む前に、土台梁符号を登録してください。" + Environment.NewLine
                               + "登録画面を開きますか？"))
                return false;
            if (!RGBControls.Forms.DodaiBeamCodeForm.Edit(owner, main)) return false;
            return (await service.GetDodaiStatusAsync(main.Id)).CanImport;
        }

        /// <summary>選んだファイルを順に取り込む。保存した件数を返す。</summary>
        public static async Task<int> ImportFilesAsync(IWin32Window owner, JwProjectMainData main, IReadOnlyList<string> paths)
        {
            if (paths.Count == 0) return 0;
            if (!LicenseGate.Require(JwLicense.Features.Parse)) return 0; // 2026年12月8日 ライセンス
            if (!await EnsureDodaiBeamCodesAsync(owner, main)) return 0; // 2026年12月10日 土台梁符号（通常はファイル選択前に確認済み）
            var service = ServiceFactory.GetInstance().CreateJwProjectMainService();
            var (parsed, planned) = await service.GetFloorCapacityAsync(main.Id);
            int remaining = Math.Max(0, JwProjectMainService.MaxImportableFloors(planned) - parsed);
            if (paths.Count > remaining)
            {
                AntdUI.Modal.open("注意", remaining == 0
                    ? JwProjectMainService.ImportBlockedReason(parsed, planned) ?? "これ以上取り込めません。"
                    : $"この工事は残り {remaining} 階分しか取り込めませんが、{paths.Count} ファイルが選択されています。\n取り込むファイルを {remaining} 個以内にしてください。");
                return 0;
            }

            var results = new List<(string File, Result Result)>();
            for (int i = 0; i < paths.Count; i++)
            {
                string label = paths.Count > 1 ? $"（{i + 1}/{paths.Count}）" : "";
                var r = await ImportOneAsync(owner, main, paths[i], label);
                results.Add((Path.GetFileName(paths[i]), r));
                int left = paths.Count - i - 1;
                if (r != Result.Saved && left > 0 &&
                    MessageBox.Show(owner, $"残り {left} ファイルの取り込みを続けますか？", "図面の取り込み",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    break;
            }

            if (paths.Count > 1)
            {
                var sb = new StringBuilder();
                foreach (var (file, r) in results)
                    sb.AppendLine((r == Result.Saved ? "○ 保存　" : r == Result.Cancelled ? "－ 中止　" : "✗ 失敗　") + file);
                int notStarted = paths.Count - results.Count;
                if (notStarted > 0) sb.AppendLine($"（未処理 {notStarted} ファイル）");
                MessageBox.Show(owner, sb.ToString(), "取り込みの結果", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return results.Count(x => x.Result == Result.Saved);
        }

        /// <summary>
        /// 1 ファイルを取り込む：開いたらすぐ解析（解析設定は顧客設定＋図面からの推定で自動的に決める）→ 図と見比べて
        /// 必要なら「再解析」で設定を変更 → 階名を確認して「保存」。
        /// </summary>
        public static async Task<Result> ImportOneAsync(IWin32Window owner, JwProjectMainData main, string path, string progressLabel = "")
        {
            try
            {
                if (!string.Equals(Path.GetExtension(path), ".jww", StringComparison.OrdinalIgnoreCase))
                {
                    AntdUI.Modal.open("エラー", string.Equals(Path.GetExtension(path), ".jws", StringComparison.OrdinalIgnoreCase)
                        ? "JWSを処理できません" : "jww ファイルを選んでください。", AntdUI.TType.Error);
                    return Result.Failed;
                }

                using var card = RGBControls.Controls.DrillWaitCard.Show(owner as Control, "図面を開いています…", Path.GetFileName(path)); // 解析画面が出るまで（解析中はその画面の進捗カード）
                // 2026年12月1日 材料（梁の型番）は取り込みでは選ばない（予算作成時に梁の幅ごとに選ぶ）
                var qita = ServiceFactory.GetInstance().CreateJwqitaService();
                JwCustDesignConstData? saved = null;
                if (main.JwCustomerDataId is long cid)
                    saved = await qita.FindCustDesignConstData(t => t.JwCustomerDataId == cid);

                var model = new JwProjectPathModel { Path = path, MainData = main, FloorName = Path.GetFileNameWithoutExtension(path) };
                // 2026年12月10日 土台梁符号（解析で梁符号が重なれば顺延する）
                model.DodaiBeamCodes = await ServiceFactory.GetInstance().CreateJwProjectMainService().GetDodaiBeamCodesAsync(main.Id);
                using var parseForm = new FileParseForm(model) { AutoImport = new FileParseForm.AutoImportOptions(saved) };
                if (!string.IsNullOrEmpty(progressLabel)) parseForm.Text += progressLabel;
                card.CloseWhenReady(parseForm);
                return parseForm.ShowDialog(owner) == DialogResult.OK ? Result.Saved : Result.Cancelled;
            }
            catch (Exception ex)
            {
                RGBControls.Errors.ErrorReporter.Report(ex, "ファイルの処理中にエラーが発生しました。");
                return Result.Failed;
            }
        }
    }
}
