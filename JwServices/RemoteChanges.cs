using JwCore;
using JwData;
using Microsoft.EntityFrameworkCore;

namespace JwServices
{
    /// <summary>
    /// 2026年12月24日 サーバーのデータが変わったかを、小さな問い合わせ 1 回で調べる（SQL Server だけ）。
    /// 変更はすべて操作履歴（JwOperationLogs）に残るので、その件数と最新の番号が同じなら読み直さなくてよい。
    /// 番号だけで判定しないのは、番号は書き込みの開始順に付き、先に始まった操作が後から確定することがあるため。
    /// </summary>
    public static class RemoteChanges
    {
        private static readonly TimeSpan Reuse = TimeSpan.FromSeconds(1);
        private static long _from = -1;
        private static (DateTime Time, long LocalVersion, string Stamp)? _last;

        /// <summary>全体の状態。画面とは別の接続で読む。続けて呼ばれたら（自分の変更が無ければ）1 秒は前の結果を使う。</summary>
        public static async Task<string> ReadAsync(bool force = false)
        {
            long local = JwDataContext.DataVersion;
            if (!force && _last is { } l && l.LocalVersion == local && DateTime.UtcNow - l.Time < Reuse) return l.Stamp;
            var stamp = await Task.Run(() =>
            {
                using var db = ServiceFactory.GetInstance().CreateContext();
                return Summary(Recent(db));
            }) + "/" + local;
            _last = (DateTime.UtcNow, local, stamp);
            return stamp;
        }

        /// <summary>1 つの階に関係する変更（その階の操作と、階を特定しない工事全体の操作）。</summary>
        internal static string ReadFloor(JwDataContext db, string floorId, long projectId) =>
            Summary(Recent(db).Where(l => l.FloorId == floorId || (l.ProjectId == projectId && (l.FloorId == null || l.FloorId == ""))));

        /// <summary>履歴は増え続けるので、最初に見たときの少し前からだけを数える。</summary>
        private static IQueryable<JwOperationLog> Recent(JwDataContext db)
        {
            var logs = db.Set<JwOperationLog>().AsNoTracking();
            if (Interlocked.Read(ref _from) < 0) Interlocked.Exchange(ref _from, Math.Max(0, (logs.Max(l => (long?)l.Id) ?? 0) - 1000));
            long from = Interlocked.Read(ref _from);
            return logs.Where(l => l.Id > from);
        }

        private static string Summary(IQueryable<JwOperationLog> logs)
        {
            var r = logs.GroupBy(_ => 1).Select(g => new { Count = g.Count(), Last = g.Max(l => l.Id) }).FirstOrDefault();
            return $"{r?.Count}/{r?.Last}";
        }

        /// <summary>接続先が変わったとき。</summary>
        internal static void Reset()
        {
            Interlocked.Exchange(ref _from, -1);
            _last = null;
        }
    }
}
