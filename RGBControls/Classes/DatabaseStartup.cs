using JwData;
using JwServices;
using JwSharedConfig.Config;
using JwSharedConfig.Models;
using RGBControls.Forms;

namespace RGBControls.Classes
{
    /// <summary>
    /// 2026年11月24日 起動時にデータの保存先を決めて ServiceFactory を初期化する（MainForm より前に呼ぶ）。
    /// ローカル：jwdata.db が無ければ作成、古ければ更新（2026年12月1日）。その後 ServiceFactory.GetInstance() が従来どおり jwdata.db を開く。
    /// リモート：接続確認 → テーブル作成／更新 → ServiceFactory.Initialize。失敗したら設定画面を出す。
    /// </summary>
    public static class DatabaseStartup
    {
        /// <summary>現在の接続先の表示用（例：「リモート：192.168.1.10 / JwData」）。</summary>
        public static string Description { get; private set; } = "ローカル";

        public static bool IsRemote { get; private set; }

        /// <summary>2026年12月24日 いま実際に使っている接続先（起動時の設定の控え）。保存済みの設定と違えば再起動待ち。</summary>
        public static DatabaseSettings Active { get; private set; } = new();

        /// <returns>false = 利用者が中止した（プログラムを終了する）。</returns>
        public static bool Initialize()
        {
            UiButtonFit.Install(); // 2026年12月3日 起動時のデータベース設定画面のボタンも文字が収まるように
            while (true)
            {
                var s = AppConfigManager.Current.Database;
                if (!s.IsRemote)
                {
                    IsRemote = false;
                    Description = "ローカル";
                    // 2026年12月1日 jwdata.db が無ければ作成、古ければ未適用のマイグレーションを適用
                    var localError = RunWithWait("データベースを準備しています…", PrepareLocal);
                    if (localError == null)
                    {
                        Active = s.Clone();
                        return true;
                    }
                    MessageBox.Show(localError, "データベース", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }

                var error = TryConnect(s);
                if (error == null)
                {
                    IsRemote = true;
                    Description = $"リモート：{s.Server} / {s.Database}";
                    Active = s.Clone();
                    return true;
                }

                // 接続できない → 設定画面（ここで「ローカル」に切り替えて起動することもできる）
                using var form = new DatabaseSettingsForm(error + "\n設定を確認して保存してください（キャンセルで終了）。");
                if (form.ShowDialog() != DialogResult.OK)
                    return false;
            }
        }

        /// <returns>エラー内容（null = 成功）。</returns>
        private static string? TryConnect(DatabaseSettings s)
        {
            var conn = SqlServerDatabase.BuildConnectionString(s.Server, s.Database, s.UserName, s.GetPassword(),
                s.TrustServerCertificate, s.ConnectTimeout);
            return RunWithWait($"データベースに接続しています…\n{s.Server} / {s.Database}", () => Connect(conn));
        }

        /// <summary>2026年12月1日 ローカル（SQLite）：作成／更新。</summary>
        /// <returns>エラー内容（null = 成功）。</returns>
        private static string? PrepareLocal()
        {
            var path = DbContextFactoryBuilder.DefaultSqlitePath;
            string? backup = null;
            try
            {
                var r = SqliteDatabase.Check(path);
                switch (r.Status)
                {
                    case SqliteDatabase.Status.NewerThanApp:
                        return "このデータベースは新しいバージョンのプログラムで更新されています。プログラムを更新してください。\n" + path;
                    case SqliteDatabase.Status.NoMigrationHistory:
                        return "このデータベースには更新履歴（__EFMigrationsHistory）が無いため、自動で更新できません。\n" + path;
                    case SqliteDatabase.Status.DatabaseMissing:
                    case SqliteDatabase.Status.NeedsUpgrade:
                        JwLogging.AppLog.Info("Local database migrate: {Status} pending={Pending} path={Path}", r.Status, r.PendingCount, path);
                        backup = SqliteDatabase.Migrate(path);
                        if (backup != null)
                            JwLogging.AppLog.Info("Local database backup: {Backup}", backup);
                        break;
                }
                JwLogging.AppLog.Info("Local database ready");
                return null;
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Local database init failed");
                return "データベースの準備に失敗しました：" + ex.Message
                    + (backup != null ? "\n更新前のバックアップ：" + backup : "");
            }
        }

        /// <summary>待機画面を出したまま work を別スレッドで実行する。</summary>
        private static string? RunWithWait(string message, Func<string?> work)
        {
            using var wait = new Form
            {
                Text = "データベース",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                ControlBox = false,
                StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new System.Drawing.Size(380, 90),
                Font = new System.Drawing.Font("Meiryo UI", 10F),
            };
            wait.Controls.Add(new Label
            {
                Text = message,
                Dock = DockStyle.Fill,
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
            });

            string? error = null;
            wait.Shown += async (_, _) =>
            {
                error = await Task.Run(work);
                wait.Close();
            };
            wait.ShowDialog();
            return error;
        }

        private static string? Connect(string conn)
        {
            try
            {
                var r = SqlServerDatabase.Check(conn);
                switch (r.Status)
                {
                    case SqlServerDatabase.Status.ConnectFailed:
                        JwLogging.AppLog.Warn("Remote database connect failed: {Error}", r.Error);
                        return "データベースに接続できません：" + r.Error;
                    case SqlServerDatabase.Status.NewerThanApp:
                        return "このデータベースは新しいバージョンのプログラムで更新されています。プログラムを更新してください。";
                    case SqlServerDatabase.Status.DatabaseMissing:
                    case SqlServerDatabase.Status.NeedsUpgrade:
                        JwLogging.AppLog.Info("Remote database migrate: {Status} pending={Pending}", r.Status, r.PendingCount);
                        SqlServerDatabase.Migrate(conn);
                        break;
                }

                ServiceFactory.Initialize(DbProviders.SqlServer, conn, enableLogging: false);
                JwLogging.AppLog.Info("Remote database ready");
                return null;
            }
            catch (Exception ex)
            {
                JwLogging.AppLog.Warn(ex, "Remote database init failed");
                return "データベースの準備に失敗しました：" + ex.Message;
            }
        }
    }
}
