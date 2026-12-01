namespace JwSharedConfig.Models
{
    /// <summary>
    /// 2026年12月1日 穴の由来（HoleCreateFrom）ごとに、上・中・下のどこへ穴をあけるかの設定（全体共通・本機の appconfig.json）。
    /// 一覧に無い由来はプログラムの既定値（JwShapeCommon.HoleFlagRules）を使う。空なら全て既定値＝従来どおり。
    /// 変更は再解析したデータから反映される（保存済みの穴は変わらない）。
    /// </summary>
    public class HoleRuleSettings
    {
        /// <summary>通常の穴あけ方式</summary>
        public List<HoleRuleEntry> Normal { get; set; } = new();

        /// <summary>最少穴あけ方式（階データの MinimalStrategy = true のとき）</summary>
        public List<HoleRuleEntry> Minimal { get; set; } = new();

        /// <summary>
        /// 2026年12月1日 G 端の上下追加穴と柱（K柱・下階柱）の上下穴の最小中心距（mm）。
        /// これ未満なら G 端の追加穴を削除し、その梁を要確認にする。既定 45。0 で無効（削除しない）。
        /// </summary>
        public double GExtraPillarMinGap { get; set; } = 45;
    }

    public class HoleRuleEntry
    {
        /// <summary>HoleCreateFrom の名前（例：Pillar）。JwCore を参照しないため文字列で持つ。</summary>
        public string CreateFrom { get; set; } = "";
        public bool Top { get; set; }
        public bool Center { get; set; }
        public bool Bottom { get; set; }
    }
}
