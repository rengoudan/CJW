using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace JwData
{
    /// <summary>
    /// 2026年12月19日 業務データ全体を 1 つの SQLite ファイルに書き出す（元のデータベースは読むだけ）。
    /// ・SQLite：オンラインバックアップ（使用中でも一貫した内容になる）。
    /// ・SQL Server：空の SQLite を作り、全表を登録順にコピーする（ID・図形の座標はそのまま）。
    /// </summary>
    public static class DatabaseSnapshot
    {
        public static void Export(JwDataContext source, string targetFile)
        {
            File.Delete(targetFile);
            if (source.Database.IsSqlite()) BackupSqlite(source.Database.GetConnectionString()!, targetFile);
            else CopyTo(source, targetFile);
        }

        private static void BackupSqlite(string connectionString, string targetFile)
        {
            using (var from = new SqliteConnection(new SqliteConnectionStringBuilder(connectionString) { Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            using (var to = new SqliteConnection(Unpooled(targetFile)))
            {
                from.Open();
                to.Open();
                from.BackupDatabase(to);
                // 削除済みのデータ（空きページに残っている）を渡さない。行の順番は変わらない
                using var cmd = to.CreateCommand();
                cmd.CommandText = "PRAGMA journal_mode = DELETE; VACUUM;";
                cmd.ExecuteNonQuery();
            }
        }

        /// <summary>全表を新しい SQLite ファイルへコピーする（SQL Server 用。検証ツールからも使う）。</summary>
        public static void CopyTo(JwDataContext source, string targetFile)
        {
            source.ChangeTracker.AutoDetectChangesEnabled = false;
            using var target = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.Sqlite, Unpooled(targetFile)));
            target.Database.SetCommandTimeout(300);
            target.Database.Migrate();
            target.ChangeTracker.AutoDetectChangesEnabled = false;
            target.Database.OpenConnection();
            using (var sync = target.Database.GetDbConnection().CreateCommand())
            {
                sync.CommandText = "PRAGMA synchronous = OFF;";
                sync.ExecuteNonQuery();
            }
            using var tx = target.Database.BeginTransaction();
            var copy = typeof(DatabaseSnapshot).GetMethod(nameof(CopySet), BindingFlags.NonPublic | BindingFlags.Static)!;
            foreach (var entity in ParentsFirst(source.Model))
            {
                // SQL Server だけの表（利用者とパスワードのハッシュ：JwUserData）は渡さない
                if (target.Model.FindEntityType(entity.ClrType) == null) continue;
                try { copy.MakeGenericMethod(entity.ClrType).Invoke(null, new object[] { source, target }); }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    throw new InvalidOperationException($"{entity.ClrType.Name}: {ex.InnerException.GetBaseException().Message}", ex.InnerException);
                }
            }
            tx.Commit();
        }

        private static void CopySet<T>(JwDataContext source, JwDataContext target) where T : class
        {
            IQueryable<T> query = source.Set<T>().AsNoTracking();
            var type = source.Model.FindEntityType(typeof(T))!;
            // 登録順（SQL Server は隠し列 RowNo、数値の主キーはその順）。SQLite は rowid 順＝登録順で返す
            if (type.FindProperty(JwDataContext.RowNoColumn) != null)
                query = query.OrderBy(e => EF.Property<long>(e, JwDataContext.RowNoColumn));
            else if (type.FindPrimaryKey() is { Properties: { Count: 1 } key } && key[0].ClrType != typeof(string))
                query = query.OrderBy(e => EF.Property<object>(e, key[0].Name));
            foreach (var row in query)
            {
                // まとめて保存すると EF が主キー順に並べ替えて登録順が変わるので、1 行ずつ保存する
                var entry = target.Entry(row);
                entry.State = EntityState.Added;
                target.SaveChanges();
                entry.State = EntityState.Detached;
            }
        }

        /// <summary>外部キーの参照先が先になる順番。</summary>
        internal static List<IEntityType> ParentsFirst(IModel model)
        {
            var rest = model.GetEntityTypes().Where(e => e.BaseType == null && !e.IsOwned()).ToList();
            var ordered = new List<IEntityType>();
            while (rest.Count > 0)
            {
                var next = rest.Where(e => e.GetForeignKeys().All(f => f.PrincipalEntityType == e || ordered.Contains(f.PrincipalEntityType))).ToList();
                if (next.Count == 0) throw new InvalidOperationException("circular foreign keys");
                ordered.AddRange(next);
                rest.RemoveAll(next.Contains);
            }
            return ordered;
        }

        internal static string Unpooled(string file) => new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString();
    }
}
