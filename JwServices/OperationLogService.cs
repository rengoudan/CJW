using JwCore;
using JwData;
using Microsoft.EntityFrameworkCore;

namespace JwServices
{
    public sealed record ProjectOperator(string Creator, string Updater, DateTime? UpdatedTime);

    /// <summary>2026年12月24日 作成者・操作履歴の読み取り（SQL Server だけ。画面とは別の DbContext で読む）。</summary>
    public static class OperationLogService
    {
        public static async Task<Dictionary<long, ProjectOperator>> GetProjectOperatorsAsync()
        {
            using var db = ServiceFactory.GetInstance().CreateContext();
            var rows = await db.JwProjectMainDatas.AsNoTracking().Select(p => new
            {
                p.Id,
                Creator = EF.Property<string?>(p, JwDataContext.CreatedUserName),
                Updater = EF.Property<string?>(p, JwDataContext.UpdatedUserName),
                Time = EF.Property<DateTime?>(p, JwDataContext.UpdatedTime),
            }).ToListAsync();
            return rows.ToDictionary(r => r.Id, r => new ProjectOperator(r.Creator ?? "", r.Updater ?? "", r.Time));
        }

        /// <summary>図面（階）→ 取り込んだ人。</summary>
        public static async Task<Dictionary<string, string>> GetFloorCreatorsAsync()
        {
            using var db = ServiceFactory.GetInstance().CreateContext();
            return await db.JwProjectSubDatas.AsNoTracking()
                .Select(s => new { s.Id, Name = EF.Property<string?>(s, JwDataContext.CreatedUserName) })
                .ToDictionaryAsync(r => r.Id, r => r.Name ?? "");
        }

        /// <summary>新しい順。projectId が null なら全体（工事に関係しない顧客・材料なども含む）。</summary>
        public static async Task<List<JwOperationLog>> GetLogsAsync(long? projectId, int max)
        {
            using var db = ServiceFactory.GetInstance().CreateContext();
            var q = db.Set<JwOperationLog>().AsNoTracking();
            if (projectId is { } id) q = q.Where(l => l.ProjectId == id);
            return await q.OrderByDescending(l => l.Id).Take(max).ToListAsync();
        }
    }
}
