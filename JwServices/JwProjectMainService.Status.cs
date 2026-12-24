using JwCore;
using Microsoft.EntityFrameworkCore;

namespace JwServices
{
    /// <summary>
    /// 2026年11月22日 階の状態列（未解析／解析済／要確認／CSV出力済）用。
    /// 读取部分只做统计，不改任何数据；ExportCount 只在 CSV 导出成功后 +1（CSV 内容不变）。
    /// </summary>
    public sealed record FloorCheck(string SubId, long MainId, int PillarRows, int BeamRows, int BeamsWithoutHoles, int BeamsDroppedGExtra = 0)
    {
        /// <summary>
        /// 柱が1本も無い・梁が1本も無い・穴が1つも無い梁がある・G 端の追加穴を削除した梁がある（2026年12月1日）、のいずれか。
        /// </summary>
        public bool NeedsCheck => PillarRows == 0 || BeamRows == 0 || BeamsWithoutHoles > 0 || BeamsDroppedGExtra > 0;

        /// <summary>要確認の理由（表示用）。</summary>
        public string Reason
        {
            get
            {
                var parts = new List<string>();
                if (BeamRows == 0) parts.Add("梁なし");
                if (PillarRows == 0) parts.Add("柱なし");
                if (BeamsWithoutHoles > 0) parts.Add($"穴なし梁 {BeamsWithoutHoles}本");
                if (BeamsDroppedGExtra > 0) parts.Add($"G端追加穴削除 {BeamsDroppedGExtra}本");
                return string.Join("・", parts);
            }
        }
    }

    public partial class JwProjectMainService
    {
        /// <summary>全階の確認用集計（読み取りのみ、追跡しない）。</summary>
        public async Task<List<FloorCheck>> GetFloorChecksAsync()
        {
            var q = context.JwProjectSubDatas.AsNoTracking().Select(s => new
            {
                s.Id,
                s.JwProjectMainDataId,
                Pillars = context.JwPillarDatas.Count(p => p.JwProjectSubDataId == s.Id),
                Beams = context.JwBeamDatas.Count(b => b.JwProjectSubDataId == s.Id),
                NoHole = context.JwBeamDatas.Count(b => b.JwProjectSubDataId == s.Id
                                                       && !context.JwHoleDatas.Any(h => h.JwBeamDataId == b.Id)),
                GDrop = context.JwBeamDatas.Count(b => b.JwProjectSubDataId == s.Id && b.HasDroppedGExtraHole),
            });
            var rows = q.ToList();
            return rows.Select(r => new FloorCheck(r.Id, r.JwProjectMainDataId, r.Pillars, r.Beams, r.NoHole, r.GDrop)).ToList();
        }

        /// <summary>
        /// 保存済みの梁ごとの穴の数（読み取りのみ）。DB に無い梁（解析直後で未保存）はキーに含まれない。
        /// 梁画面の「要確認のみ」用（状態列・階画面と同じ「穴が 0 個」の判定にそろえる）。
        /// </summary>
        public Dictionary<string, int> GetSavedHoleCounts(IEnumerable<string> beamIds)
        {
            var ids = beamIds.Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
            if (IsSqlServer) // 1 回にまとめる
                return context.JwBeamDatas.AsNoTracking().Where(b => ids.Contains(b.Id))
                    .Select(b => new { b.Id, Count = context.JwHoleDatas.Count(h => h.JwBeamDataId == b.Id) }).ToDictionary(b => b.Id, b => b.Count);
            var result = context.JwBeamDatas.AsNoTracking().Where(b => ids.Contains(b.Id)).Select(b => b.Id).ToList()
                .ToDictionary(id => id, _ => 0);
            foreach (var g in context.JwHoleDatas.AsNoTracking().Where(h => ids.Contains(h.JwBeamDataId))
                         .GroupBy(h => h.JwBeamDataId).Select(g => new { g.Key, Count = g.Count() }).ToList())
                if (result.ContainsKey(g.Key)) result[g.Key] = g.Count;
            return result;
        }

        /// <summary>2026年12月4日 梁画面で手動追加した穴（HoleCreateFrom.Manual）を持つ保存済みの梁の Id。</summary>
        public HashSet<string> GetBeamIdsWithManualHoles(IEnumerable<string> beamIds)
        {
            var ids = beamIds.Where(i => !string.IsNullOrEmpty(i)).Distinct().ToList();
            return context.JwHoleDatas.AsNoTracking()
                .Where(h => ids.Contains(h.JwBeamDataId) && h.FirstCreateFrom == HoleCreateFrom.Manual)
                .Select(h => h.JwBeamDataId).Distinct().ToList()
                .ToHashSet();
        }

        /// <summary>CSV 導出に成功したときに呼ぶ。更新後の回数を返す（階が見つからなければ -1）。</summary>
        public Task<int> IncrementExportCountAsync(string subId) => WriteAsync(async () =>
        {
            var sub = context.JwProjectSubDatas.Find(subId);
            if (sub == null) return -1;
            sub.ExportCount += 1;
            context.SaveChanges();
            return sub.ExportCount;
        });
    }
}
