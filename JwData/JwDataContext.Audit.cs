using JwCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace JwData
{
    /// <summary>操作している利用者（SQL Server でログインしたときだけ設定する。null なら操作者の記録をしない）。</summary>
    public sealed record AuditUser(long Id, string Name)
    {
        public static AuditUser? Current { get; set; }
    }

    /// <summary>
    /// 2026年12月24日 操作者の記録（SQL Server だけ。SQLite の動作・モデルは変えない）。
    /// ・主なデータ（AuditedTypes）に、作成者・最終更新者・更新日時の隠し列を持たせる。
    /// ・1 回の操作（BaseService.WriteAsync）の変更をまとめて、操作履歴（JwOperationLogs）に 1 行書く。業務データと同じトランザクション。
    /// ・値が変わった列だけを更新する（全列を書き戻すと、ほかの利用者の変更を古い値で上書きしてしまう）。
    /// </summary>
    public partial class JwDataContext
    {
        public const string CreatedUserId = "CreatedUserId";
        public const string CreatedUserName = "CreatedUserName";
        public const string UpdatedUserId = "UpdatedUserId";
        public const string UpdatedUserName = "UpdatedUserName";
        public const string UpdatedTime = "UpdatedTime";

        private static readonly Type[] AuditedTypes =
        {
            typeof(JwProjectMainData), typeof(JwProjectSubData), typeof(JwCustomerData), typeof(JwCustDesignConstData),
            typeof(JwMaterialTypeData), typeof(JwMaterialData), typeof(JwBudgetMainData),
        };

        private OperationBatch? _operation;

        private bool IsAuditing => AuditUser.Current != null && Database.IsSqlServer();

        private static void ConfigureAudit(ModelBuilder modelBuilder)
        {
            foreach (var type in AuditedTypes)
            {
                var eb = modelBuilder.Entity(type);
                eb.Property<long?>(CreatedUserId);
                eb.Property<string?>(CreatedUserName).HasMaxLength(50);
                eb.Property<long?>(UpdatedUserId);
                eb.Property<string?>(UpdatedUserName).HasMaxLength(50);
                eb.Property<DateTime?>(UpdatedTime);
            }
            modelBuilder.Entity<JwOperationLog>(eb =>
            {
                eb.ToTable("JwOperationLogs");
                eb.Property(l => l.UserName).HasMaxLength(50);
                eb.Property(l => l.MachineName).HasMaxLength(100);
                eb.Property(l => l.Action).HasMaxLength(20);
                eb.Property(l => l.Target).HasMaxLength(200);
                eb.Property(l => l.ProjectName).HasMaxLength(200);
                eb.Property(l => l.FloorId).HasMaxLength(50);
                eb.Property(l => l.FloorName).HasMaxLength(100);
                eb.HasIndex(l => new { l.ProjectId, l.Id });
            });
            modelBuilder.Entity<JwLocalSync>(eb =>
            {
                eb.ToTable("JwLocalSyncs");
                eb.Property(s => s.SourceKey).HasMaxLength(64);
                eb.Property(s => s.MachineName).HasMaxLength(100);
                eb.Property(s => s.UserName).HasMaxLength(50);
                eb.HasIndex(s => s.SourceKey).IsUnique();
            });
        }

        /// <summary>1 回の操作の始まり（トランザクションの中で呼ぶ）。</summary>
        public void BeginOperation(string name)
        {
            _operation = IsAuditing ? new OperationBatch(name) : null;
        }

        /// <summary>操作の取り消し（ロールバックしたとき）。</summary>
        public void DiscardOperation() => _operation = null;

        /// <summary>まとめた変更を操作履歴に書く（コミットの直前に呼ぶ）。</summary>
        public async Task CompleteOperationAsync()
        {
            var batch = _operation;
            _operation = null;
            if (batch == null || AuditUser.Current is not { } user) return;
            var log = await batch.BuildAsync(this).ConfigureAwait(false);
            if (log == null) return;
            await WriteLogAsync(log, user).ConfigureAwait(false);

            // 梁・穴だけを変えたときも、その階と工事の最終更新者を残す
            if (log.ProjectId is { } projectId && batch.ShouldTouch(typeof(JwProjectMainData), projectId))
                await TouchAsync(JwProjectMainDatas.Where(p => p.Id == projectId), user).ConfigureAwait(false);
            if (log.FloorId is { } floorId && batch.ShouldTouch(typeof(JwProjectSubData), floorId))
                await TouchAsync(JwProjectSubDatas.Where(s => s.Id == floorId), user).ConfigureAwait(false);
        }

        private static Task<int> TouchAsync<T>(IQueryable<T> rows, AuditUser user) where T : class =>
            rows.ExecuteUpdateAsync(s => s
                .SetProperty(e => EF.Property<long?>(e, UpdatedUserId), user.Id)
                .SetProperty(e => EF.Property<string?>(e, UpdatedUserName), user.Name)
                .SetProperty(e => EF.Property<DateTime?>(e, UpdatedTime), _ => DateTime.Now));

        /// <summary>変更追跡を通さずに書く（画面が持っている未保存の変更を巻き込まない）。</summary>
        internal Task WriteLogAsync(JwOperationLog log, AuditUser user) => Database.ExecuteSqlAsync($"""
            INSERT INTO JwOperationLogs (Time, UserId, UserName, MachineName, Action, Target, ProjectId, ProjectName, FloorId, FloorName, Detail)
            VALUES (SYSDATETIME(), {user.Id}, {Cut(user.Name, 50)}, {Cut(Environment.MachineName, 100)}, {Cut(log.Action, 20)}, {Cut(log.Target, 200)},
                    {log.ProjectId}, {Cut(log.ProjectName, 200)}, {log.FloorId}, {Cut(log.FloorName, 100)}, {log.Detail})
            """);

        internal static string Cut(string? text, int max) =>
            text == null ? "" : text.Length <= max ? text : text[..(max - 1)] + "…";

        /// <summary>
        /// 追跡していないエンティティを更新する前に呼ぶ。元の値をデータベースから読み、変わった列が分かるようにする
        /// （隠し列はエンティティに無いので、読まないまま全列を書くと消えてしまう）。
        /// </summary>
        public async Task AttachForUpdateAsync<T>(T entity) where T : class
        {
            if (!Database.IsSqlServer())
            {
                Set<T>().Attach(entity);
                return;
            }
            var entry = Entry(entity);
            if (entry.State != EntityState.Detached) return; // 追跡中のものを Attach すると、元の値が今の値で上書きされて変更が分からなくなる
            Set<T>().Attach(entity);
            var stored = await entry.GetDatabaseValuesAsync();
            if (stored == null) return;
            entry.OriginalValues.SetValues(stored);
            foreach (var p in entry.Properties)
                if (p.Metadata.IsShadowProperty()) p.CurrentValue = stored[p.Metadata];
        }

        /// <summary>保存する変更を集め、作成者・更新者を入れる（DetectChanges の後に呼ぶ）。</summary>
        private void CollectChanges(AuditUser user)
        {
            foreach (var entry in ChangeTracker.Entries().ToList())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        if (IsAudited(entry))
                        {
                            entry.Property(CreatedUserId).CurrentValue = user.Id;
                            entry.Property(CreatedUserName).CurrentValue = Cut(user.Name, 50);
                        }
                        _operation!.Add(entry.State, entry.Entity, null);
                        break;
                    case EntityState.Deleted:
                        _operation!.Add(entry.State, entry.Entity, null);
                        break;
                    case EntityState.Modified:
                        var changed = new List<ValueChange>();
                        foreach (var p in entry.Properties.Where(p => p.IsModified).ToList())
                        {
                            if (p.Metadata.GetValueComparer().Equals(p.OriginalValue, p.CurrentValue)) p.IsModified = false;
                            else if (!p.Metadata.IsShadowProperty()) changed.Add(new ValueChange(p.Metadata.Name, p.OriginalValue, p.CurrentValue));
                        }
                        if (changed.Count == 0) break;
                        if (IsAudited(entry) && changed.Any(c => c.Property != nameof(JwProjectSubData.ExportCount)))
                        {
                            Stamp(entry, UpdatedUserId, user.Id);
                            Stamp(entry, UpdatedUserName, Cut(user.Name, 50));
                            Stamp(entry, UpdatedTime, DateTime.Now);
                        }
                        _operation!.Add(entry.State, entry.Entity, changed);
                        break;
                }
            }
        }

        private static bool IsAudited(EntityEntry entry) => AuditedTypes.Contains(entry.Metadata.ClrType);

        /// <summary>ほかの利用者が更新した後でも必ず書く（手元の元の値は古いことがある）。</summary>
        private static void Stamp(EntityEntry entry, string property, object value)
        {
            var p = entry.Property(property);
            p.CurrentValue = value;
            p.IsModified = true;
        }

        /// <summary>WriteAsync の外で直接保存されたときも、1 回の操作として記録する。</summary>
        private int SaveAudited(bool acceptAllChangesOnSuccess)
        {
            bool own = _operation == null;
            using var tx = own && Database.CurrentTransaction == null ? Database.BeginTransaction() : null;
            bool detect = ChangeTracker.AutoDetectChangesEnabled;
            if (own) BeginOperation("Save");
            try
            {
                ChangeTracker.AutoDetectChangesEnabled = false; // 直前の HasChanges で検出済み（件数が多いと遅い）
                CollectChanges(AuditUser.Current!);
                int n = base.SaveChanges(acceptAllChangesOnSuccess);
                if (own)
                {
                    Task.Run(CompleteOperationAsync).GetAwaiter().GetResult();
                    tx?.Commit();
                }
                return n;
            }
            catch
            {
                if (own) DiscardOperation();
                throw;
            }
            finally { ChangeTracker.AutoDetectChangesEnabled = detect; }
        }

        private async Task<int> SaveAuditedAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken)
        {
            bool own = _operation == null;
            await using var tx = own && Database.CurrentTransaction == null ? await Database.BeginTransactionAsync(cancellationToken) : null;
            bool detect = ChangeTracker.AutoDetectChangesEnabled;
            if (own) BeginOperation("Save");
            try
            {
                ChangeTracker.AutoDetectChangesEnabled = false;
                CollectChanges(AuditUser.Current!);
                int n = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
                if (own)
                {
                    await CompleteOperationAsync();
                    if (tx != null) await tx.CommitAsync(cancellationToken);
                }
                return n;
            }
            catch
            {
                if (own) DiscardOperation();
                throw;
            }
            finally { ChangeTracker.AutoDetectChangesEnabled = detect; }
        }
    }
}
