namespace JwLicense
{
    /// <summary>
    /// 2026年12月8日 利用確認サーバー（JwLicenseServer）の場所と公開鍵。
    /// </summary>
    public static class LicenseDefaults
    {
        /// <summary>
        /// サーバーの URL（この後ろに /api/checkin が付く）。サーバーを置く場所が決まったら書き換える。
        /// 開発・検証用に、環境変数 RGBJW_LICENSE_URL があればそちらを使う
        /// （応答は公開鍵で署名を確認するので、別のサーバーに向けても「許可」は偽造できない）。
        /// 2026年12月13日 サーバーは exe を直接実行（HTTPS 44309、サブパスなし＝サーバー側 PathBase は空）。
        /// 自動更新（RGBJWMain/AppUpdater.cs）もこの URL を使う。
        /// </summary>
        public const string ServerUrl = "https://www.rgballwin.com:44309";

        /// <summary>
        /// サーバーの署名を確認する公開鍵。サーバーの App_Data/signing-key.pem と対（管理画面の「设置」に表示される）。
        /// 鍵を作り直したら、ここも書き換えて配布し直す必要がある。
        /// </summary>
        public const string PublicKey = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEVcj3EGoXHE56dnZHvjBe889EZ6IvedhqOer3h2okcVird1odgQLr69oBhKvZTUZILnC6b3cg/CZWyQzsEWosHQ==";

        public const string UrlEnvironmentVariable = "RGBJW_LICENSE_URL";

        public static string ResolveServerUrl()
        {
            string? fromEnv = Environment.GetEnvironmentVariable(UrlEnvironmentVariable);
            return string.IsNullOrWhiteSpace(fromEnv) ? ServerUrl : fromEnv.Trim();
        }

        /// <summary>確認結果の保存先（利用者ごと。プログラムのフォルダには置かない＝更新で消えない）。</summary>
        public static string CacheFile => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RGBJW", "license.dat");

        public static LicenseOptions CreateOptions(string appVersion) => new()
        {
            ServerUrl = ResolveServerUrl(),
            PublicKey = PublicKey,
            CacheFile = CacheFile,
            AppVersion = appVersion,
        };
    }
}
