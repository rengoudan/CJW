using JwCore;
using JwShapeCommon.ColorInference;
using RGBControls.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年11月29日 図面を開いてすぐ解析するときに使う解析設定を決める。
    ///   1) 開始設定：図面から推定した色（JwwColorInference）を基準に、顧客設定の色はこの図面に根拠がある項目だけ使う
    ///      （同じ顧客でも図面ごとに画法が違うことがある。ParseTrials.StartFrom）。
    ///   2) 試行解析（ParseTrials）：項目ごとに、顧客設定・推定・推定の他の候補・同じ色の別の描き方で実際に解析し、
    ///      結果が最も良いものを採用する（推定や顧客設定のどちらかを先に選ばせない）。
    ///   3) 採用した設定を解析画面の上部に 1 行で表示し、「試行結果」で候補ごとの結果の図を見比べられる。
    /// （旧：顧客設定と推定が食い違うときに「推定で解析／顧客設定で解析」を先に選ばせていた。ParseSettingsChoiceForm は廃止）
    /// </summary>
    internal static class AutoParseSettings
    {
        /// <summary>行の値の出どころ。Trial＝顧客設定でも推定の 1 位でもない候補を試行で採用。</summary>
        public enum Source { Saved, Inferred, Trial, NotFound, Manual }

        /// <summary>
        /// 解析設定が未保存の顧客で使う「継手の近接距離」（NearSpliteMax）。設定画面の初期値 0 のままだと
        /// 継手記号が梁に一致せず梁が切断されない。既存の顧客設定は 10 件中 8 件が 5。
        /// </summary>
        public const double NewCustomerNearSpliteMax = 5;

        /// <param name="Missing">使う色の図形がこの図面に 1 つも無い（推定できた場合のみ判定）</param>
        /// <param name="Adopted">試行解析で採用した候補の結果（試行していなければ null）</param>
        public sealed record Row(string Setting, string Short, string Role, int Color, PillarDrawingMethod? Method,
                                 Source Source, JwwColorInference.Role? Inferred, int SavedColor, PillarDrawingMethod? SavedMethod,
                                 bool Missing, TrialResult? Adopted = null, bool HasSaved = false,
                                 LianjieParsingMethod? LjMethod = null, LianjieParsingMethod? SavedLjMethod = null)
        {
            /// <summary>顧客設定では未設定の項目を、この図面に図形があるので使った。</summary>
            public bool EnabledFromUnset => HasSaved && SavedColor < 0 && Color >= 0;

            public bool LowConfidence => Inferred != null && Inferred.Color >= 0 && Inferred.Confidence < ColorInferenceForm.ConfidentThreshold;

            /// <summary>顧客設定がある項目で、試行の結果、顧客設定と違う設定を採用した。</summary>
            public bool ChangedFromSaved => SavedColor >= 0 && (SavedColor != Color || (Method.HasValue && SavedMethod.HasValue && Method != SavedMethod)
                                                                   || (Color >= 0 && LjMethod.HasValue && SavedLjMethod.HasValue && LjMethod != SavedLjMethod));
        }

        /// <summary>
        /// 解析設定画面の項目（名前は CustomerDesignSetting.InferableSettings と同じ）。
        /// 2026年11月29日 「梁符号の文字」は外した：柱符号の文字は内容（C1・C3-280 など）で選ぶようになり、
        /// 文字色は C で始まる文字が無い図面での予備にしか使わないため。文字色は顧客設定（または解析設定画面の値）のまま使う。
        /// </summary>
        private static readonly (string Setting, string Short, string Role, bool HasMethod)[] Items =
        {
            ("梁輪郭線", "梁", ColorRoles.Beam, false),
            ("柱", "柱", ColorRoles.Pillar, true),
            ("継手記号", "継手", ColorRoles.Cutting, true),
            ("下階柱記号", "下階柱", ColorRoles.DownPillar, false),
            ("ブレース", "ブレース", ColorRoles.Lianjie, false),
            // 2026年12月4日 追加の穴（下階柱と同じ × の形。梁中心線上の × の色の組で区別する）。顧客設定には保存しない
            (AddedHoleSetting, AddedHoleSetting, ColorRoles.AddedHole, false),
        };

        /// <summary>解析設定画面で追加の穴の色を置くコンボの名前（CustomerDesignSetting.InferableSettings と同じ）。</summary>
        public const string AddedHoleSetting = "追加の穴";

        private static (int Color, PillarDrawingMethod? Method) SavedValue(JwCustDesignConstData? c, string role) => role switch
        {
            ColorRoles.Beam => (c?.BeamParseColorNumber ?? -1, null),
            ColorRoles.Pillar => (c?.BeamPillarParseColor ?? -1, c?.PillarDrawingMethod ?? default),
            ColorRoles.Cutting => (c?.BeamSplitParseColor ?? -1, c?.SplitDrawingMethod ?? default),
            ColorRoles.DownPillar => (c?.DownPillarColorNumber ?? -1, null),
            ColorRoles.AddedHole => (-1, null),
            _ => (c?.LianjieColorNumber ?? -1, null),
        };

        private static PillarDrawingMethod? MethodOf(JwwColorInference.Role r) =>
            r.Method == null ? null : Enum.Parse<PillarDrawingMethod>(r.Method);

        private static bool IsMissing(JwwColorInference? inference, int color) =>
            inference != null && color >= 0 && inference.CountOf(color, false) == 0;

        private static bool SameAsInferred(JwwColorInference.Role? inf, int color, PillarDrawingMethod? method) =>
            inf is { Color: >= 0 } && inf.Color == color && (method == null || MethodOf(inf) == null || MethodOf(inf) == method);

        /// <summary>
        /// 開始設定（試行解析の起点）。2026年11月29日 図面に合わせて項目ごとに決める（ParseTrials.StartFrom）：
        /// 顧客設定の色にこの図面での根拠があればそのまま、無ければ推定値に差し替え、顧客設定で未設定でも
        /// この図面に図形があれば推定値を使う。顧客設定が無ければ推定値（見つからない項目は未設定）。
        /// 差し替えた理由を notes に返す。
        /// </summary>
        /// <param name="basis">
        /// 2026年11月29日 開始の基準にする設定（画法の記憶が見つかったときはその設定）。null なら顧客設定。
        /// 行の「顧客設定から変更」の表示は常に顧客設定と比べる。
        /// </param>
        public static List<Row> Plan(JwCustDesignConstData? saved, JwwColorInference? inference, List<string>? notes = null,
                                     TrialSettings? basis = null, string basisLabel = "顧客設定")
        {
            var basisTrial = basis ?? (saved == null ? null : ToTrial(saved));
            var baseline = basisTrial ?? new TrialSettings(-1, -1, default, -1, default, -1, -1);
            var start = ParseTrials.StartFrom(basisTrial, inference, baseline, notes, basisLabel);
            return Rows(saved, inference, start, null);
        }

        /// <summary>試行解析で採用した設定を行にする。</summary>
        public static List<Row> FromTrials(JwCustDesignConstData? saved, JwwColorInference? inference, ParseTrials trials) =>
            Rows(saved, inference, trials.Chosen, trials);

        private static List<Row> Rows(JwCustDesignConstData? saved, JwwColorInference? inference, TrialSettings chosen, ParseTrials? trials)
        {
            var rows = new List<Row>();
            foreach (var (setting, shortName, role, hasMethod) in Items)
            {
                var (savedColor, savedMethod) = SavedValue(saved, role);
                var (color, method) = chosen.ValueOf(role);
                if (!hasMethod) method = null;
                var inf = inference?[role];
                // 追加の穴は顧客設定に保存しないので、顧客設定との比較・「未設定 → 使用」の表示の対象にしない
                bool hasSaved = saved != null && role != ColorRoles.AddedHole;
                Source src = hasSaved && savedColor == color && (!hasMethod || savedMethod == method) ? Source.Saved
                           : color < 0 ? Source.NotFound
                           : SameAsInferred(inf, color, method) || trials == null ? Source.Inferred
                           : Source.Trial;
                // 兜底で試し直した場合は同じ値の結果が 2 つある：採用した設定のもの → 有効なもの を優先
                var adopted = trials?.ResultsOf(role).Where(r => r.IsAdoptedIn(chosen))
                                    .OrderByDescending(r => r.Settings == chosen).ThenByDescending(r => r.Valid).FirstOrDefault();
                rows.Add(new Row(setting, shortName, role, color, method, src, inf,
                                 savedColor, hasMethod && saved != null ? savedMethod : null, IsMissing(inference, color), adopted, hasSaved,
                                 role == ColorRoles.Lianjie ? chosen.LianjieMethod : null,
                                 role == ColorRoles.Lianjie && saved != null ? saved.LianjieParsingMethod : null));
            }
            return rows;
        }

        /// <summary>解析設定画面で選び直した結果（手動）を行にする。画面で選んだ値をそのまま使う（図面に合わせて差し替えない）。</summary>
        public static List<Row> FromManual(JwCustDesignConstData settings, JwwColorInference? inference) =>
            Rows(settings, inference, ToTrial(settings), null).Select(r => r with { Source = Source.Manual }).ToList();

        /// <summary>解析設定画面に引き継ぐ変更（全項目を明示的に渡す）。</summary>
        public static List<ColorInferenceForm.Change> ToChanges(IEnumerable<Row> rows) =>
            rows.Select(r => new ColorInferenceForm.Change(r.Setting, r.Color, r.Method)).ToList();

        /// <summary>行に含まれる連結の解析方式（解析設定画面に引き継ぐ。無ければ null＝画面の値のまま）。</summary>
        public static LianjieParsingMethod? LianjieMethodOf(IEnumerable<Row> rows) =>
            rows.FirstOrDefault(r => r.Role == ColorRoles.Lianjie)?.LjMethod;

        /// <summary>試行解析の設定を解析設定画面に引き継ぐ変更にする。</summary>
        public static List<ColorInferenceForm.Change> ToChanges(TrialSettings s) =>
            Items.Select(it =>
            {
                var (color, method) = s.ValueOf(it.Role);
                return new ColorInferenceForm.Change(it.Setting, color, it.HasMethod ? method : null);
            }).ToList();

        /// <summary>顧客設定の値を試行解析の設定にする。</summary>
        public static TrialSettings ToTrial(JwCustDesignConstData c) =>
            new(c.BeamParseColorNumber, c.BeamPillarParseColor, c.PillarDrawingMethod, c.BeamSplitParseColor, c.SplitDrawingMethod,
                c.DownPillarColorNumber, c.LianjieColorNumber, c.LianjieParsingMethod);

        /// <summary>解析画面の上部に出す 1 行。warn=true なら確認を促す表示にする。</summary>
        public static string Describe(IReadOnlyList<Row> rows, out bool warn)
        {
            string head = rows.All(r => r.Source == Source.Manual) ? "解析設定（手動）"
                        : rows.Any(r => r.Adopted != null) ? "解析設定（試行解析で採用）"
                        : rows.Any(r => r.Source == Source.Inferred) ? "解析設定（図面から推定）"
                        : "解析設定（顧客設定）";
            var parts = rows.Select(r =>
            {
                string v = r.Color < 0 ? "なし" : ColorPreviewForm.ColorName(r.Color) + (r.Method is { } m ? "/" + ColorInferenceForm.MethodName(m) : "")
                         + (r.Color >= 0 && r.LjMethod is { } lj ? "/" + TrialSettings.LianjieMethodName(lj) : "");
                string mark = r.Missing ? "（⚠ この色の図形なし）"
                            : r.Source != Source.Manual && r.ChangedFromSaved
                                ? $"（顧客設定 {ColorPreviewForm.ColorName(r.SavedColor)}{(r.SavedMethod is { } sm && r.Method.HasValue ? "/" + ColorInferenceForm.MethodName(sm) : "")}" +
                                  $"{(r.SavedLjMethod is { } slj && r.LjMethod.HasValue ? "/" + TrialSettings.LianjieMethodName(slj) : "")} から変更）"
                            : r.Source != Source.Manual && r.EnabledFromUnset ? "（顧客設定は未設定 → 図面にあるため使用）"
                            : r.Source == Source.Inferred && r.Adopted == null && r.LowConfidence ? "（△ 推定の確信度 低）"
                            : "";
                return $"{r.Short} {v}{mark}";
            });
            warn = rows.Any(r => r.Missing || (r.Source != Source.Manual && (r.ChangedFromSaved || r.EnabledFromUnset))
                                 || (r.Source == Source.Inferred && r.Adopted == null && r.LowConfidence));
            return $"{head}：" + string.Join("　", parts) +
                   (warn ? "　→ 図と見比べ、違っていれば「試行結果」で他の候補を選ぶか「再解析」で設定を変更" : "");
        }
    }
}
