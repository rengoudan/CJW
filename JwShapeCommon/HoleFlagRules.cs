using JwCore;
using System;
using System.Collections.Generic;

namespace JwShapeCommon
{
    /// <summary>
    /// 2026年12月1日 HoleCreateFrom → 上（HasTop）・中（HasCenter）・下（HasBottom）の対応表。
    /// もとは JwExtend.AddAnyHoleCore に書き込まれていた表で、既定値はそれと同じ。
    /// 全体共通（顧客に関係しない）。通常方式と最少方式（JwFileConsts.MinimalStrategy）の2表を持つ。
    /// 設定値は appconfig.json（HoleRules）から RGBControls 側で読み込み、TrySet で上書きする。
    /// </summary>
    public static class HoleFlagRules
    {
        private static readonly Dictionary<HoleCreateFrom, (bool top, bool center, bool bottom)> DefaultNormal = new()
        {
            [HoleCreateFrom.Pillar] = (true, true, false),
            [HoleCreateFrom.DownPillar] = (false, true, true),
            [HoleCreateFrom.JieChu] = (true, true, true),
            [HoleCreateFrom.JieChuG] = (false, true, false),
            [HoleCreateFrom.FengeJ] = (false, true, false),
            [HoleCreateFrom.AddedHole] = (true, false, false),
        };

        private static readonly Dictionary<HoleCreateFrom, (bool top, bool center, bool bottom)> DefaultMinimal = new()
        {
            [HoleCreateFrom.Pillar] = (true, true, false),
            [HoleCreateFrom.DownPillar] = (false, true, true),
            [HoleCreateFrom.JieChu] = (false, true, false),
            [HoleCreateFrom.JieChuG] = (false, true, false),
            [HoleCreateFrom.FengeJ] = (false, true, false),
            [HoleCreateFrom.AddedHole] = (true, false, false),
        };

        // 解析中に読まれるため、書き換えは新しい辞書を作って差し替える
        private static volatile Dictionary<(bool minimal, HoleCreateFrom from), (bool top, bool center, bool bottom)> _map = BuildDefaults();

        private static Dictionary<(bool, HoleCreateFrom), (bool, bool, bool)> BuildDefaults()
        {
            var map = new Dictionary<(bool, HoleCreateFrom), (bool, bool, bool)>();
            foreach (var kv in DefaultNormal) map[(false, kv.Key)] = kv.Value;
            foreach (var kv in DefaultMinimal) map[(true, kv.Key)] = kv.Value;
            return map;
        }

        /// <summary>プログラムの既定値（一覧に無い由来は穴なし）。</summary>
        public static (bool top, bool center, bool bottom) GetDefault(bool minimal, HoleCreateFrom from)
        {
            var table = minimal ? DefaultMinimal : DefaultNormal;
            return table.TryGetValue(from, out var f) ? f : (false, false, false);
        }

        /// <summary>現在の設定値（設定が無ければ既定値）。</summary>
        public static (bool top, bool center, bool bottom) Get(bool minimal, HoleCreateFrom from)
        {
            return _map.TryGetValue((minimal, from), out var f) ? f : (false, false, false);
        }

        /// <summary>全て既定値に戻す。</summary>
        public static void ResetToDefaults() => _map = BuildDefaults();

        /// <summary>
        /// 1件上書きする。由来の名前が HoleCreateFrom に無ければ false（古い設定ファイルなど）。
        /// 回帰チェックツールから反射で呼ぶため、引数は基本型のみ。
        /// </summary>
        public static bool TrySet(bool minimal, string createFrom, bool top, bool center, bool bottom)
        {
            if (!Enum.TryParse<HoleCreateFrom>(createFrom, out var from) || !Enum.IsDefined(typeof(HoleCreateFrom), from))
                return false;
            var map = new Dictionary<(bool, HoleCreateFrom), (bool, bool, bool)>(_map)
            {
                [(minimal, from)] = (top, center, bottom)
            };
            _map = map;
            return true;
        }
    }
}
