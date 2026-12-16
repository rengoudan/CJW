namespace JwSharedConfig.Models
{
    /// <summary>
    /// 2026年12月10日 連結（BR8）の取付点の位置（mm）。勝方・敗方の梁の幅（100 / 200）の組み合わせごと。
    ///   Side：勝方の中心線から取付点までの距離（勝方の幅方向）
    ///   Along：敗方の孔組中心（G 孔）から連結孔・取付点までの距離（勝方の長さ方向）
    /// 全体共通・本機の appconfig.json。変更は再解析したデータから反映される。
    /// 既定値：勝方 100 → Side 28（従来の EllipseSpacing/2）、勝方 200 → 78；敗方 100 → Along 84（従来）、敗方 200 → 134。
    /// </summary>
    public class LianjieOffsetSettings
    {
        public double W100L100Side { get; set; } = 28;
        public double W100L100Along { get; set; } = 84;

        public double W200L100Side { get; set; } = 78;
        public double W200L100Along { get; set; } = 84;

        public double W100L200Side { get; set; } = 28;
        public double W100L200Along { get; set; } = 134;

        public double W200L200Side { get; set; } = 78;
        public double W200L200Along { get; set; } = 134;

        /// <summary>
        /// 2026年12月16日 同じ位置の両側の敗方が 100 と 200 で、100 側にしか連結がない場合も敗方 200 の Along を使うか（既定 true）。
        /// 200 側に連結がある場合は、この設定に関係なく両側とも敗方 200 の値。
        /// </summary>
        public bool Opposite200Always { get; set; } = true;

        /// <summary>
        /// 2026年12月16日 両側の敗方を「同じ位置」とみなす中心線の差（mm、この値未満。既定 10）。0 = 敗方 200 を優先しない。
        /// </summary>
        public double SamePositionTolerance { get; set; } = 10;

        /// <summary>
        /// 2026年12月10日 敗方の G 端が 200×200 の勝方に接するとき、梁符号の計算に使う芯長から差し引く量（mm）。
        /// OneEnd：片端だけ該当（既定 50）、BothEnds：両端とも該当（既定 100）。0 = 差し引かない。
        /// </summary>
        public double Winner200CodeDeductionOneEnd { get; set; } = 50;

        public double Winner200CodeDeductionBothEnds { get; set; } = 100;

        /// <summary>
        /// 2026年12月10日 200×200 勝方の連結端点孔の CSV 行：Y 座以降を手動で指定するか（false = 自動・従来どおり）。
        /// 項目：Y座,横穴数,横ピッチ,縦穴数,縦ピッチ,マーク番号,フランジ
        /// </summary>
        public bool Winner200CsvManual { get; set; }
        public double Winner200CsvY { get; set; } = -78;
        public int Winner200CsvHorizontalCount { get; set; } = 1;
        public double Winner200CsvHorizontalPitch { get; set; } = 156;
        public int Winner200CsvVerticalCount { get; set; } = 1;
        public double Winner200CsvVerticalPitch { get; set; }
        public string Winner200CsvMark { get; set; } = "";
        public string Winner200CsvFlange { get; set; } = "";
    }
}
