namespace JwLicense
{
    /// <summary>
    /// 2026年12月8日 機能の識別子（サーバーの「级别」で端末ごとに許可する。JwLicenseServer の Features と同じ文字列）。
    /// </summary>
    public static class Features
    {
        /// <summary>図面の取り込み・解析。</summary>
        public const string Parse = "parse";

        /// <summary>梁製造 CSV の出力。</summary>
        public const string Csv = "csv";

        /// <summary>一括出力。</summary>
        public const string Batch = "batch";

        /// <summary>3D 表示（建物全体・梁）。</summary>
        public const string View3D = "3d";

        /// <summary>色の自動推定。</summary>
        public const string Color = "color";

        /// <summary>表示名（利用できないときの案内に使う）。</summary>
        public static string DisplayName(string feature) => feature switch
        {
            Parse => "図面の取り込み",
            Csv => "梁製造CSV",
            Batch => "一括出力",
            View3D => "3D 表示",
            Color => "色の自動推定",
            _ => feature,
        };
    }
}
