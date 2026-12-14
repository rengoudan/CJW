using JwShapeCommon;
using JwSharedConfig.Config;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月15日 appconfig.json の値を解析・出力用の定数（JwFileConsts 等）へ反映する処理を 1 か所にまとめる。
    /// 起動時（MainForm）と「設定」画面の保存時に使う。値と保存形式は従来どおり（画面の整理のみ）。
    /// </summary>
    public static class SettingsApplier
    {
        /// <summary>起動時：全ての設定を反映する（従来の MainForm コンストラクターと同じ順番）。</summary>
        public static void ApplyAll()
        {
            ApplyCsv();
            JwFileConsts.ExcludeDegenerateRectangles = AppConfigManager.Current.Parse.ExcludeDegenerateRectangles;
            HoleRuleConfig.ApplyFromConfig(); // 2026年12月1日 穴の由来ごとの上・中・下
            LianjieOffsetConfig.ApplyFromConfig(); // 2026年12月10日 連結（BR8）取付点の位置
        }

        /// <summary>CSV 出力の設定（穴数・ピッチ・孔径・Y 調整・小数）を反映する。</summary>
        public static void ApplyCsv()
        {
            var csv = AppConfigManager.Current.Csv;
            JwFileConsts.CsvHxJianju = csv.Hxjianju;
            JwFileConsts.CsvHxNum = csv.Hxnum;
            JwFileConsts.CsvZxJianju = csv.Zxjianju;
            JwFileConsts.CsvZxNum = csv.Zxnum;
            JwFileConsts.EllipseDiameter = csv.Kongjing;
            JwFileConsts.CsvYTiaozheng = csv.Ytiaozheng;
            JwFileConsts.CsvAllowDecimal = csv.AllowDecimal; // 2026年12月1日
        }

        /// <summary>CSV 出力の設定画面（CsvSettings）の値を保存して反映する。</summary>
        public static void SaveCsv(Forms.CsvSettings form)
        {
            var csv = AppConfigManager.Current.Csv;
            csv.Hxnum = form.Hxnum;
            csv.Hxjianju = form.Hxjianju;
            csv.Zxnum = form.Zxnum;
            csv.Zxjianju = form.Zxjianju;
            csv.Kongjing = form.Kongjing;
            csv.Ytiaozheng = form.Ytiaozheng;
            csv.AllowDecimal = form.AllowDecimal;
            AppConfigManager.Save();
            ApplyCsv();
        }

        /// <summary>試験機能「退化矩形を除外」を保存して反映する（再解析したデータから有効）。</summary>
        public static void SaveExcludeDegenerate(bool value)
        {
            JwFileConsts.ExcludeDegenerateRectangles = value;
            var cfg = AppConfigManager.Current;
            if (cfg.Parse.ExcludeDegenerateRectangles == value) return;
            cfg.Parse.ExcludeDegenerateRectangles = value;
            AppConfigManager.Save();
        }
    }
}
