using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace JwData
{
    /// <summary>
    /// 2026年12月1日 ローカル（SQLite）データベースの確認・初期化。
    /// ・jwdata.db が無い → 新規作成して全マイグレーションを適用（全テーブル作成）
    /// ・既存の jwdata.db → __EFMigrationsHistory と比べて未適用のマイグレーションだけ適用（適用前にバックアップ）
    /// </summary>
    public static class SqliteDatabase
    {
        public enum Status
        {
            /// <summary>jwdata.db が無い（起動時に作成）</summary>
            DatabaseMissing,
            /// <summary>未適用のマイグレーションがある（起動時に更新）</summary>
            NeedsUpgrade,
            /// <summary>このプログラムより新しいバージョンで更新済み（プログラムの更新が必要）</summary>
            NewerThanApp,
            /// <summary>テーブルはあるがマイグレーション履歴が無い（EnsureCreated で作られた古い形式。自動更新できない）</summary>
            NoMigrationHistory,
            Ready,
        }

        public sealed record CheckResult(Status Status, int PendingCount);

        /// <summary>バックアップの保存先（2026年12月13日 データと同じ %LocalAppData%\RGBJW\backup に移した）。</summary>
        public static string BackupDirectory => JwSharedConfig.AppDataPaths.BackupDirectory;

        /// <summary>残すバックアップの数（古いものから削除）。</summary>
        private const int KeepBackups = 10;

        private static string ConnectionString(string dbPath) => $"Data Source={dbPath}";

        public static CheckResult Check(string? dbPath = null)
        {
            dbPath ??= DbContextFactoryBuilder.DefaultSqlitePath;
            if (!File.Exists(dbPath) || new FileInfo(dbPath).Length == 0)
                return new CheckResult(Status.DatabaseMissing, 0);

            if (!HasMigrationHistory(dbPath) && HasUserTables(dbPath))
                return new CheckResult(Status.NoMigrationHistory, 0);

            using var ctx = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.Sqlite, ConnectionString(dbPath)));
            var known = ctx.Database.GetMigrations().ToHashSet();
            var applied = ctx.Database.GetAppliedMigrations().ToList();
            // 履歴にあってプログラムに無いマイグレーションのうち、プログラムの最新より新しいものだけを「新しいバージョンで更新済み」とみなす。
            // それより古いものは削除済みの旧マイグレーション（例：20250628072856_lianjie-add）なので無視する（Migrate も無視する）。
            var latestKnown = known.Max(StringComparer.Ordinal) ?? "";
            if (applied.Any(m => !known.Contains(m) && string.CompareOrdinal(m, latestKnown) > 0))
                return new CheckResult(Status.NewerThanApp, 0);
            var pending = known.Count(m => !applied.Contains(m));
            return new CheckResult(pending > 0 ? Status.NeedsUpgrade : Status.Ready, pending);
        }

        /// <summary>
        /// データベース作成・テーブル作成／更新。既存ファイルを更新する場合は先にバックアップを取る。
        /// </summary>
        /// <returns>作成したバックアップのパス（新規作成時は null）。</returns>
        public static string? Migrate(string? dbPath = null)
        {
            dbPath ??= DbContextFactoryBuilder.DefaultSqlitePath;
            var backup = File.Exists(dbPath) && new FileInfo(dbPath).Length > 0 ? Backup(dbPath) : null;

            using var ctx = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.Sqlite, ConnectionString(dbPath)));
            ctx.Database.SetCommandTimeout(300);
            ctx.Database.Migrate();
            return backup;
        }

        /// <summary>jwdata.db を backup\jwdata_yyyyMMdd_HHmmss.db にコピーする。</summary>
        public static string Backup(string dbPath)
        {
            // プールに残った接続がファイルを掴んだままにならないようにしてからコピー
            SqliteConnection.ClearAllPools();

            Directory.CreateDirectory(BackupDirectory);
            var name = Path.GetFileNameWithoutExtension(dbPath);
            var target = Path.Combine(BackupDirectory, $"{name}_{DateTime.Now:yyyyMMdd_HHmmss}.db");
            File.Copy(dbPath, target, overwrite: true);

            foreach (var old in new DirectoryInfo(BackupDirectory).GetFiles($"{name}_*.db")
                         .OrderByDescending(f => f.Name).Skip(KeepBackups))
            {
                try { old.Delete(); } catch { /* 削除できなくても続行 */ }
            }
            return target;
        }

        private static bool HasMigrationHistory(string dbPath) =>
            Scalar(dbPath, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='__EFMigrationsHistory'") > 0;

        private static bool HasUserTables(string dbPath) =>
            Scalar(dbPath, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'") > 0;

        private static long Scalar(string dbPath, string sql)
        {
            using var conn = new SqliteConnection(ConnectionString(dbPath));
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
    }
}
