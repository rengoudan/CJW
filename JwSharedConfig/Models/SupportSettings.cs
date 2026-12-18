namespace JwSharedConfig.Models
{
    /// <summary>2026年12月19日 サポート用の設定（この PC だけ）。</summary>
    public class SupportSettings
    {
        /// <summary>販売元（サポート）が、この PC の業務データを取得することを許可する。既定は許可（画面には出さない。止めるときは appconfig.json で false にする）。</summary>
        public bool AllowDataCapture { get; set; } = true;
    }
}
