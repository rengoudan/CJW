using JwData;
using JwServices;
using JwShapeCommon.ColorInference;
using JwSharedConfig;
using RGBControls.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年12月24日 SQL Server へ初めてログインしたとき、この PC のローカルデータ（SQLite）を同期する（JwData/LocalDataSync.cs）。
    /// 同期が終わるまで主画面は開かない。同期するデータが無い PC では何も出さない。
    /// </summary>
    internal static class LocalSyncStartup
    {
        /// <returns>false = 中止した（プログラムを終了する）。</returns>
        public static bool Initialize(AuditUser user)
        {
            UseServerStyleProfiles();
            string file = DbContextFactoryBuilder.DefaultSqlitePath;
            while (true)
            {
                string? copy = null;
                try
                {
                    string key = LocalDataSync.SourceKey(JwLicense.MachineId.Get(), file);
                    using (var server = ServiceFactory.GetInstance().CreateContext())
                        if (LocalDataSync.IsDone(server, key)) return true;

                    switch (SqliteDatabase.Check(file).Status)
                    {
                        case SqliteDatabase.Status.DatabaseMissing:
                            return true;
                        case SqliteDatabase.Status.NewerThanApp:
                            throw new InvalidOperationException("ローカルのデータベースは新しいバージョンのプログラムで更新されています。プログラムを更新してください。");
                        case SqliteDatabase.Status.NoMigrationHistory:
                            throw new InvalidOperationException("ローカルのデータベースには更新履歴（__EFMigrationsHistory）が無いため、同期できません。");
                    }

                    copy = Path.Combine(Path.GetTempPath(), $"rgbjw-sync-{Guid.NewGuid():N}.db");
                    LocalDataSync.CreateCopy(file, copy);
                    LocalDataSync.Counts counts;
                    using (var local = LocalDataSync.Open(copy)) counts = LocalDataSync.Count(local);
                    if (counts.IsEmpty) return true;

                    using var form = new LocalSyncForm(counts, user, progress => Run(copy, key, user, progress));
                    return form.ShowDialog() == DialogResult.OK;
                }
                catch (Exception ex)
                {
                    JwLogging.AppLog.Error(ex, "Local data sync preparation failed");
                    if (MessageBox.Show($"ローカルデータの同期を準備できません：{ex.Message}\n{file}", "ローカルデータの同期",
                            MessageBoxButtons.RetryCancel, MessageBoxIcon.Error) != DialogResult.Retry) return false;
                }
                finally
                {
                    if (copy != null) DeleteCopy(copy);
                }
            }
        }

        /// <returns>null = ほかで同期済み。</returns>
        private static LocalDataSync.Result? Run(string copy, string key, AuditUser user, IProgress<(int, int)> progress)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using var local = LocalDataSync.Open(copy);
            using var server = ServiceFactory.GetInstance().CreateContext();
            var result = LocalDataSync.Run(local, server, user, key, progress);
            JwLogging.AppLog.Info("Local data sync: {Summary} {Ms}ms", result?.Summary ?? "already done", sw.ElapsedMilliseconds);
            if (result != null) CopyStyleProfiles(result.CustomerIds);
            return result;
        }

        /// <summary>画法の記憶は顧客番号で引く。番号がローカルと違うので、接続先ごとに別のファイルを使う。</summary>
        private static void UseServerStyleProfiles()
        {
            var db = DatabaseStartup.Active;
            string name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes($"{db.Server}|{db.Database}".ToLowerInvariant())))[..12];
            StyleProfileStore.CurrentPath = Path.Combine(Path.GetDirectoryName(StyleProfileStore.DefaultPath)!, $"style-profiles.sqlserver-{name}.json");
        }

        private static void CopyStyleProfiles(IReadOnlyDictionary<long, long> customerIds)
        {
            try
            {
                if (!File.Exists(StyleProfileStore.DefaultPath) || File.Exists(StyleProfileStore.CurrentPath)) return;
                var profiles = StyleProfileStore.Load(StyleProfileStore.DefaultPath).Profiles;
                foreach (var p in profiles)
                    p.CustomerId = p.CustomerId is { } old && customerIds.TryGetValue(old, out long id) ? id : null;
                var target = new StyleProfileStore();
                target.Profiles.AddRange(profiles);
                target.Save();
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "画法の記憶を引き継げませんでした"); // 解析の開始設定に使うだけなので続ける
            }
        }

        private static void DeleteCopy(string copy)
        {
            foreach (var f in new[] { copy, copy + "-wal", copy + "-shm", copy + "-journal" })
            {
                try { File.Delete(f); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { JwLogging.AppLog.Warn(ex, "Sync copy not deleted: {File}", f); }
            }
        }
    }
}
