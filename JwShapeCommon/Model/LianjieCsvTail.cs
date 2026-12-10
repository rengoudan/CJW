using System.Globalization;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月10日 200×200 勝方の連結（BR8）端点孔（非標準孔距の翼缘孔）の CSV 行で、Y 座以降の項目。
    /// CSV 1 行：穴径,絶相,先尾両端,X座,Y座,横穴数,横ピッチ,縦穴数,縦ピッチ,マーク番号,フランジ
    /// Manual = false：従来どおり自動（Y = -(孔距/2 + Y 調整量)、横穴数 1、横ピッチ = 孔距、縦穴数 1、縦ピッチ = CSV 設定の縦ピッチ）。
    /// Manual = true：ここで設定した値をそのまま出力する（右面・左面とも）。
    /// 「連結の設定」（LianjieOffsetForm）で変更、appconfig.json（LianjieOffsets.Winner200Csv*）に保存。CSV 出力時に反映（再解析は不要）。
    /// </summary>
    public sealed class LianjieCsvTail
    {
        public bool Manual { get; set; }
        public double Y { get; set; } = -78;
        public int HorizontalCount { get; set; } = 1;
        public double HorizontalPitch { get; set; } = 156;
        public int VerticalCount { get; set; } = 1;
        public double VerticalPitch { get; set; }
        /// <summary>マーク番号（空なら空欄）</summary>
        public string Mark { get; set; } = "";
        /// <summary>フランジ（空なら出力しない）</summary>
        public string Flange { get; set; } = "";

        public LianjieCsvTail Clone() => (LianjieCsvTail)MemberwiseClone();

        /// <summary>自動のときの値（孔距 pairPitch の場合）。手動に切り替えたときの初期値にも使う。</summary>
        public static LianjieCsvTail Auto(double pairPitch) => new()
        {
            Manual = false,
            Y = -(pairPitch / 2 + JwFileConsts.CsvYTiaozheng),
            HorizontalCount = 1,
            HorizontalPitch = pairPitch,
            VerticalCount = 1,
            VerticalPitch = JwFileConsts.CsvZxJianju,
        };

        /// <summary>Y 座以降の CSV 文字列（行末の改行は含まない）。例：-78.0,1,156.0,1,0.0,</summary>
        public string ToCsvTail()
        {
            var ci = CultureInfo.InvariantCulture;
            var s = string.Join(",",
                Y.ToString("0.0", ci),
                HorizontalCount.ToString(ci),
                HorizontalPitch.ToString("0.0", ci),
                VerticalCount.ToString(ci),
                VerticalPitch.ToString("0.0", ci),
                Clean(Mark));
            var flange = Clean(Flange);
            return flange.Length == 0 ? s : s + "," + flange;
        }

        /// <summary>カンマ・改行は CSV の列を崩すので除く</summary>
        private static string Clean(string? v) =>
            (v ?? "").Replace(",", "").Replace("\r", "").Replace("\n", "").Trim();
    }
}
