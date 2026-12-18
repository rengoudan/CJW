using JwSharedConfig.Models;

namespace JwSharedConfig.Config
{
    public class AppConfig
    {
        //public ApiSettings Api { get; set; } = new();
        public CsvSettings Csv { get; set; } = new();

        public ParseSettings Parse { get; set; } = new();

        /// <summary>2026年11月22日 画面操作（出力先フォルダの記憶など）</summary>
        public UiSettings Ui { get; set; } = new();

        /// <summary>2026年11月24日 データの保存先（ローカル SQLite／リモート SQL Server）。再起動後に反映。</summary>
        public DatabaseSettings Database { get; set; } = new();

        /// <summary>2026年12月1日 穴の由来ごとの上・中・下（全体共通）。再解析後に反映。</summary>
        public HoleRuleSettings HoleRules { get; set; } = new();

        /// <summary>2026年12月10日 連結（BR8）取付点の位置（勝方・敗方の幅の組み合わせごと）。再解析後に反映。</summary>
        public LianjieOffsetSettings LianjieOffsets { get; set; } = new();

        /// <summary>2026年12月19日 サポート（データ取得の許可）</summary>
        public SupportSettings Support { get; set; } = new();
        //public FeatureFlags Features { get; set; } = new();
    }
}
