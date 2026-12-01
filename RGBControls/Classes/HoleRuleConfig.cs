using JwCore;
using JwShapeCommon;
using JwSharedConfig.Config;
using JwSharedConfig.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月1日 appconfig.json の HoleRules と HoleFlagRules（解析で使う表）の受け渡し。
    /// </summary>
    public static class HoleRuleConfig
    {
        /// <summary>設定ファイルの値を解析用の表に反映する（起動時・保存後）。</summary>
        public static void ApplyFromConfig()
        {
            HoleFlagRules.ResetToDefaults();
            var rules = AppConfigManager.Current.HoleRules ?? new HoleRuleSettings();
            foreach (var e in rules.Normal ?? new List<HoleRuleEntry>())
                HoleFlagRules.TrySet(false, e.CreateFrom, e.Top, e.Center, e.Bottom);
            foreach (var e in rules.Minimal ?? new List<HoleRuleEntry>())
                HoleFlagRules.TrySet(true, e.CreateFrom, e.Top, e.Center, e.Bottom);
        }

        /// <summary>
        /// 表を保存する。既定値と同じ行は書かない（後でプログラムの既定値が変わっても追随できるように）。
        /// </summary>
        public static void Save(
            IReadOnlyDictionary<HoleCreateFrom, (bool top, bool center, bool bottom)> normal,
            IReadOnlyDictionary<HoleCreateFrom, (bool top, bool center, bool bottom)> minimal)
        {
            var cfg = AppConfigManager.Current;
            cfg.HoleRules = new HoleRuleSettings
            {
                Normal = ToEntries(false, normal),
                Minimal = ToEntries(true, minimal),
            };
            AppConfigManager.Save();
            ApplyFromConfig();
        }

        private static List<HoleRuleEntry> ToEntries(bool isMinimal, IReadOnlyDictionary<HoleCreateFrom, (bool top, bool center, bool bottom)> table)
        {
            return table
                .Where(kv => kv.Value != HoleFlagRules.GetDefault(isMinimal, kv.Key))
                .OrderBy(kv => (int)kv.Key)
                .Select(kv => new HoleRuleEntry
                {
                    CreateFrom = kv.Key.ToString(),
                    Top = kv.Value.top,
                    Center = kv.Value.center,
                    Bottom = kv.Value.bottom,
                })
                .ToList();
        }
    }
}
