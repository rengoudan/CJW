using System.Runtime.CompilerServices;
using JwCore;
using JwData;
using JwShapeCommon;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace JwServices
{
    /// <summary>
    /// 2026年12月24日 SQL Server のときだけ使う処理（離れたサーバーを複数人で使うため、通信の回数を減らし、同時操作でも正しくする）。
    /// SQLite は従来の処理のまま。どちらも結果（内容・並び順・操作履歴）は同じになるようにする。
    /// </summary>
    public partial class JwProjectMainService
    {
        // ───────── 同時操作 ─────────

        /// <summary>
        /// 工事の行をロックし、最新の値にして返す（同じ工事の取り込み・削除・付け直しを 1 つずつ行う。別の工事は待たない）。
        /// トランザクションが終わるまで有効。ほかの利用者が削除していたら null。
        /// </summary>
        private JwProjectMainData? LockProject(long mainId) =>
            context.ToListFresh(context.JwProjectMainDatas.FromSql($"SELECT * FROM JwProjectMainDatas WITH (UPDLOCK, HOLDLOCK, ROWLOCK) WHERE Id = {mainId}"))
                .FirstOrDefault();

        private JwProjectMainData LockExistingProject(long mainId) =>
            LockProject(mainId) ?? throw new InvalidOperationException("工事が見つかりません。ほかの利用者が削除した可能性があります。一覧を更新してください。");

        /// <summary>取り込みの直前の確認。ロックの中で数えるので、2 人が同時に取り込んでも上限を超えない。</summary>
        private void LockForImport(long mainId)
        {
            var main = LockExistingProject(mainId);
            int parsed = context.JwProjectSubDatas.Count(s => s.JwProjectMainDataId == mainId);
            if (ImportBlockedReason(parsed, main.FloorQuantity) is { } reason) throw new FloorLimitException(reason);
        }

        /// <summary>
        /// 削除がほかの操作とデッドロックしたら、こちらを取り消してやり直す（相手の編集を優先する）。
        /// 削除は最初からやり直しても同じ結果になる。
        /// </summary>
        private async Task DeleteWithRetryAsync(Action delete, string operation)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    await WriteAsync(async () =>
                    {
                        context.Database.ExecuteSqlRaw("SET DEADLOCK_PRIORITY LOW");
                        delete();
                    }, operation);
                    return;
                }
                catch (Exception ex) when (attempt < 3 && context.Database.CurrentTransaction == null && IsDeadlock(ex)) { }
            }
        }

        private static bool IsDeadlock(Exception? ex)
        {
            for (; ex != null; ex = ex.InnerException)
                if (ex is SqlException { Number: 1205 }) return true;
            return false;
        }

        // ───────── 削除 ─────────

        private void DeleteFloorRemote(string subId)
        {
            var place = context.JwProjectSubDatas.AsNoTracking().Where(s => s.Id == subId).Select(s => new { s.JwProjectMainDataId }).FirstOrDefault();
            if (place == null)
            {
                DetachFloors(new HashSet<string> { subId }); // ほかの利用者が削除済み
                return;
            }
            var main = LockProject(place.JwProjectMainDataId);
            DeleteFloors(new List<string> { subId });
            if (main != null) RecountProject(main);
        }

        private void DeleteProjectRemote(long mainId)
        {
            var main = LockProject(mainId);
            if (main != null)
            {
                var floors = context.JwProjectSubDatas.AsNoTracking().Where(s => s.JwProjectMainDataId == mainId).Select(s => s.Id).ToList();
                DeleteFloors(floors);
                context.ReportDeleted<JwDodaiBeamCodeData>(context.JwDodaiBeamCodeDatas.Where(d => d.JwProjectMainDataId == mainId).ExecuteDelete());
                if (context.JwProjectMainDatas.Where(m => m.Id == mainId).ExecuteDelete() > 0) context.ReportDeleted(main); // 予算は外部キーで一緒に消える
            }
            Detach("JwProjectMainDataId", id => id is long l && l == mainId);
            foreach (var e in context.ChangeTracker.Entries<JwProjectMainData>().Where(e => e.Entity.Id == mainId).ToList())
            {
                var customer = e.Entity.JwCustomerData;
                e.State = EntityState.Detached;
                customer?.JwProjectMainDatas.Remove(e.Entity);
            }
        }

        /// <summary>図面をサーバー上で直接消す（先に全行を読み込まない）。履歴に出す件数は、従来と同じ表だけ。</summary>
        private void DeleteFloors(List<string> ids)
        {
            if (ids.Count == 0) return;
            var floors = context.JwProjectSubDatas.AsNoTracking().Where(s => ids.Contains(s.Id)).ToList(); // 履歴用の名前
            context.ReportDeleted<JwHoleData>(context.JwHoleDatas
                .Where(h => context.JwBeamDatas.Any(b => b.Id == h.JwBeamDataId && ids.Contains(b.JwProjectSubDataId))).ExecuteDelete());
            context.ReportDeleted<JwBeamData>(context.JwBeamDatas.Where(b => ids.Contains(b.JwProjectSubDataId)).ExecuteDelete());
            context.ReportDeleted<JwPillarData>(context.JwPillarDatas.Where(p => ids.Contains(p.JwProjectSubDataId)).ExecuteDelete());
            context.ReportDeleted<JwLinkPartData>(context.JwLinkPartDatas.Where(p => ids.Contains(p.JwProjectSubDataId)).ExecuteDelete());
            context.ReportDeleted<JwLianjieData>(context.JwLianjieDatas.Where(p => ids.Contains(p.JwProjectSubDataId)).ExecuteDelete());
            context.JwProjectSubDatas.Where(s => ids.Contains(s.Id)).ExecuteDelete(); // 残りの子は外部キーで一緒に消える
            foreach (var f in floors) context.ReportDeleted(f);
            DetachFloors(ids.ToHashSet());
        }

        /// <summary>消えた図面を、画面が共有しているデータからも外す（失敗してロールバックしたら RestoreTracker が戻す）。</summary>
        private void DetachFloors(HashSet<string> ids)
        {
            var beams = context.ChangeTracker.Entries<JwBeamData>().Where(b => ids.Contains(b.Entity.JwProjectSubDataId)).Select(b => b.Entity.Id).ToHashSet();
            Detach("JwBeamDataId", id => id is string s && beams.Contains(s));
            Detach("JwProjectSubDataId", id => id is string s && ids.Contains(s));
            foreach (var e in context.ChangeTracker.Entries<JwProjectSubData>().Where(e => ids.Contains(e.Entity.Id)).ToList())
            {
                var main = e.Entity.JwProjectMainData;
                Release(e); // 先に外す（追跡中に一覧から抜くと、EF がもう一度削除しようとする）
                main?.JwProjectSubDatas.Remove(e.Entity);
            }
        }

        private void Detach(string foreignKey, Func<object?, bool> match)
        {
            foreach (var e in context.ChangeTracker.Entries().ToList())
                if (e.Metadata.FindProperty(foreignKey) is { } p && match(e.Property(p).CurrentValue)) Release(e);
        }

        private void Release(EntityEntry e)
        {
            if (e.State == EntityState.Unchanged) ReleasedInWrite.Add(e.Entity);
            e.State = EntityState.Detached;
        }

        /// <summary>工事の合計（ReCalculateMain と同じ値）をサーバーで数える。</summary>
        private void RecountProject(JwProjectMainData main)
        {
            long id = main.Id;
            var floors = context.JwProjectSubDatas.Where(s => s.JwProjectMainDataId == id);
            var c = context.JwProjectMainDatas.AsNoTracking().Where(m => m.Id == id).Select(_ => new
            {
                Floors = floors.Count(),
                Beams = context.JwBeamDatas.Count(b => floors.Any(s => s.Id == b.JwProjectSubDataId)),
                Pillars = context.JwPillarDatas.Count(p => floors.Any(s => s.Id == p.JwProjectSubDataId)),
                K = context.JwPillarDatas.Count(p => p.BaseType == PillarBaseType.KPillar && floors.Any(s => s.Id == p.JwProjectSubDataId)),
                Single = context.JwPillarDatas.Count(p => p.BaseType == PillarBaseType.SinglePillar && floors.Any(s => s.Id == p.JwProjectSubDataId)),
                B = context.JwLinkPartDatas.Count(l => l.GouJianType == GouJianType.B && floors.Any(s => s.Id == l.JwProjectSubDataId)),
                BG = context.JwLinkPartDatas.Count(l => l.GouJianType == GouJianType.BG && floors.Any(s => s.Id == l.JwProjectSubDataId)),
            }).Single();
            main.ParsedQuantity = c.Floors;
            main.BeamsNumber = c.Beams;
            main.PillarCount = c.Pillars;
            main.KPillarCount = c.K;
            main.SinglePillarCount = c.Single;
            main.BCount = c.B;
            main.BGCount = c.BG;
            context.SaveChanges();
        }

        // ───────── 読み取り ─────────

        private sealed class FloorState
        {
            public string? Floor, Beams;
            public (DateTime Time, string Stamp) Last;
        }

        /// <summary>読み込んだ階が、いつの状態か（階のエンティティごと）。</summary>
        private static readonly ConditionalWeakTable<JwProjectSubData, FloorState> FloorStates = new();

        /// <summary>階の今の状態。1 つの操作の中で何度も呼ばれるので、2 秒は前の結果を使う。</summary>
        private string FloorStamp(JwProjectSubData sub, FloorState state)
        {
            if (state.Last.Stamp != null && DateTime.UtcNow - state.Last.Time < TimeSpan.FromSeconds(2)) return state.Last.Stamp;
            state.Last = (DateTime.UtcNow, RemoteChanges.ReadFloor(context, sub.Id, sub.JwProjectMainDataId));
            return state.Last.Stamp;
        }

        /// <summary>階の中身。読み込み済みで、その後だれも変えていなければ読まない。変わっていれば最新にする。</summary>
        private void LoadFloorRemote(JwProjectSubData sub)
        {
            context.Attach(sub);
            var state = FloorStates.GetOrCreateValue(sub);
            var stamp = FloorStamp(sub, state); // 読む前の状態を覚える（読んでいる間の変更は次に読み直す）
            if (state.Floor == stamp && context.Entry(sub).Collection(s => s.JwBeamDatas).IsLoaded) return;

            string id = sub.Id;
            var parent = new[] { sub };
            context.LoadFresh(parent, s => s.JwBeamDatas, context.JwBeamDatas.Where(x => x.JwProjectSubDataId == id));
            context.LoadFresh(parent, s => s.JwPillarDatas, context.JwPillarDatas.Where(x => x.JwProjectSubDataId == id));
            context.LoadFresh(parent, s => s.JwLinkPartDatas, context.JwLinkPartDatas.Where(x => x.JwProjectSubDataId == id));
            context.LoadFresh(parent, s => s.JwLianjieDatas, context.JwLianjieDatas.Where(x => x.JwProjectSubDataId == id));
            context.LoadFresh(parent, s => s.JwDownPillarDatas, context.JwDownPillarDatas.Where(x => x.JwProjectSubDataId == id));
            context.LoadFresh(parent, s => s.JwCuttings, context.JwCuttings.Where(x => x.JwProjectSubDataId == id));
            context.LoadFresh(parent, s => s.JwAddedHoles, context.JwAddedHoleMarkDatas.Where(x => x.JwProjectSubDataId == id));
            state.Floor = stamp;
        }

        /// <summary>
        /// 階のすべての梁の穴と垂直梁情報。梁 1 本ごとに 2 回問い合わせると、離れたサーバーでは往復の待ち時間だけで
        /// 十数秒かかる → 階ごとに 1 回ずつ読む。
        /// </summary>
        private void LoadFloorBeamsRemote(JwProjectSubData sub)
        {
            var beams = sub.JwBeamDatas.ToList();
            if (beams.Count == 0) return;
            context.AttachRange(beams);
            var state = FloorStates.GetOrCreateValue(sub);
            var stamp = FloorStamp(sub, state);
            if (state.Beams == stamp && beams.All(b => context.Entry(b).Collection(x => x.JwHoles).IsLoaded)) return;

            string id = sub.Id;
            context.LoadFresh(beams, b => b.JwBeamVerticalDatas,
                context.JwBeamVerticalDatas.Where(v => context.JwBeamDatas.Any(b => b.Id == v.JwBeamDataId && b.JwProjectSubDataId == id)));
            context.LoadFresh(beams, b => b.JwHoles,
                context.JwHoleDatas.Where(h => context.JwBeamDatas.Any(b => b.Id == h.JwBeamDataId && b.JwProjectSubDataId == id)));
            state.Beams = stamp;
        }

        private Dictionary<string, FloorBeamLength> FloorBeamLengthsRemote(long mainId) =>
            context.InRowOrder(context.JwBeamDatas.AsNoTracking().Where(b => context.JwProjectSubDatas.Any(s => s.Id == b.JwProjectSubDataId && s.JwProjectMainDataId == mainId)))
                .Select(b => new { b.JwProjectSubDataId, b.WidthType, b.Length }).ToList()
                .GroupBy(b => b.JwProjectSubDataId)
                .ToDictionary(g => g.Key, g => FloorBeamLength.Of(g.Select(b => new JwBeamData { WidthType = b.WidthType, Length = b.Length })));
    }
}
