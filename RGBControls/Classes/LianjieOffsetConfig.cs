using JwShapeCommon;
using JwSharedConfig.Config;
using JwSharedConfig.Models;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月10日 appconfig.json の LianjieOffsets（連結 BR8 取付点の位置）と JwFileConsts.LianjieSide / LianjieAlong の受け渡し。
    /// 配列の添字：[勝方, 敗方]（0 = 幅 100、1 = 幅 200）。
    /// </summary>
    public static class LianjieOffsetConfig
    {
        public const double MaxValue = 1000;

        /// <summary>設定ファイルの値を解析用の表に反映する（起動時・保存後）。</summary>
        public static void ApplyFromConfig()
        {
            var s = AppConfigManager.Current.LianjieOffsets ?? new LianjieOffsetSettings();
            var side = new double[2, 2];
            var along = new double[2, 2];
            Set(side, 0, 0, s.W100L100Side, true); Set(along, 0, 0, s.W100L100Along, false);
            Set(side, 1, 0, s.W200L100Side, true); Set(along, 1, 0, s.W200L100Along, false);
            Set(side, 0, 1, s.W100L200Side, true); Set(along, 0, 1, s.W100L200Along, false);
            Set(side, 1, 1, s.W200L200Side, true); Set(along, 1, 1, s.W200L200Along, false);
            JwFileConsts.LianjieSide = side;
            JwFileConsts.LianjieAlong = along;
            JwFileConsts.LianjieOpposite200Always = s.Opposite200Always;
            JwFileConsts.LianjieSamePositionTolerance = NormalizeDeduction(s.SamePositionTolerance, JwFileConsts.LianjieSamePositionToleranceDefault);
            JwFileConsts.Winner200CodeDeductionOneEnd = NormalizeDeduction(s.Winner200CodeDeductionOneEnd, JwFileConsts.Winner200CodeDeductionOneEndDefault);
            JwFileConsts.Winner200CodeDeductionBothEnds = NormalizeDeduction(s.Winner200CodeDeductionBothEnds, JwFileConsts.Winner200CodeDeductionBothEndsDefault);
            // 2026年12月10日 200×200 勝方の連結端点孔の CSV（Y 座以降）。値がおかしければ自動に戻す
            var csv = new LianjieCsvTail
            {
                Manual = s.Winner200CsvManual,
                Y = s.Winner200CsvY,
                HorizontalCount = s.Winner200CsvHorizontalCount,
                HorizontalPitch = s.Winner200CsvHorizontalPitch,
                VerticalCount = s.Winner200CsvVerticalCount,
                VerticalPitch = s.Winner200CsvVerticalPitch,
                Mark = s.Winner200CsvMark ?? "",
                Flange = s.Winner200CsvFlange ?? "",
            };
            if (csv.Manual && !IsValidCsvTail(csv)) csv.Manual = false;
            JwFileConsts.Winner200LianjieCsv = csv;
        }

        /// <summary>2026年12月10日 連結端点孔 CSV の手動値の範囲：Y は ±MaxValue、穴数は 1～99、ピッチは 0～MaxValue</summary>
        public static bool IsValidCsvTail(LianjieCsvTail t) =>
            !double.IsNaN(t.Y) && Math.Abs(t.Y) <= MaxValue
            && t.HorizontalCount is >= 1 and <= 99 && t.VerticalCount is >= 1 and <= 99
            && !double.IsNaN(t.HorizontalPitch) && t.HorizontalPitch is >= 0 and <= MaxValue
            && !double.IsNaN(t.VerticalPitch) && t.VerticalPitch is >= 0 and <= MaxValue;

        /// <summary>2026年12月10日 梁符号の芯長差し引き量：0 以上 MaxValue 以下、それ以外は既定値。</summary>
        public static double NormalizeDeduction(double v, double def) =>
            double.IsNaN(v) || v < 0 || v > MaxValue ? def : v;

        private static void Set(double[,] table, int w, int l, double v, bool isSide)
        {
            var def = isSide ? JwFileConsts.LianjieSideDefault : JwFileConsts.LianjieAlongDefault;
            table[w, l] = Normalize(v, def[w, l]);
        }

        /// <summary>負数・NaN・大きすぎる値は既定値にする。</summary>
        public static double Normalize(double v, double def) =>
            double.IsNaN(v) || v <= 0 || v > MaxValue ? def : v;

        /// <summary>保存して解析用の表に反映する。side / along は [勝方, 敗方]。oneEnd / bothEnds は梁符号の芯長差し引き量（片端・両端）。csv は 200×200 勝方の連結端点孔の CSV（Y 座以降）。opposite200Always は両側の敗方が 100／200 で 100 側だけに連結がある場合も 200 の値を使うか。samePositionTolerance は両側の敗方を同じ位置とみなす中心線の差（mm）。</summary>
        public static void Save(double[,] side, double[,] along, double oneEnd, double bothEnds, LianjieCsvTail csv, bool opposite200Always, double samePositionTolerance)
        {
            var cfg = AppConfigManager.Current;
            cfg.LianjieOffsets = new LianjieOffsetSettings
            {
                W100L100Side = side[0, 0], W100L100Along = along[0, 0],
                W200L100Side = side[1, 0], W200L100Along = along[1, 0],
                W100L200Side = side[0, 1], W100L200Along = along[0, 1],
                W200L200Side = side[1, 1], W200L200Along = along[1, 1],
                Opposite200Always = opposite200Always,
                SamePositionTolerance = samePositionTolerance,
                Winner200CodeDeductionOneEnd = oneEnd,
                Winner200CodeDeductionBothEnds = bothEnds,
                Winner200CsvManual = csv.Manual,
                Winner200CsvY = csv.Y,
                Winner200CsvHorizontalCount = csv.HorizontalCount,
                Winner200CsvHorizontalPitch = csv.HorizontalPitch,
                Winner200CsvVerticalCount = csv.VerticalCount,
                Winner200CsvVerticalPitch = csv.VerticalPitch,
                Winner200CsvMark = csv.Mark ?? "",
                Winner200CsvFlange = csv.Flange ?? "",
            };
            AppConfigManager.Save();
            ApplyFromConfig();
        }
    }
}
