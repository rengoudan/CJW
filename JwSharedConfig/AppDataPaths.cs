namespace JwSharedConfig
{
    /// <summary>
    /// 2026年12月13日 利用者データの置き場所：%LocalAppData%\RGBJW（ライセンス・ログと同じフォルダ）。
    /// プログラムのフォルダはインストーラー（Velopack）が更新のたびに入れ替えるので、
    /// ローカルDB（jwdata.db）・バックアップ・設定（appconfig.json）はここに置く。
    /// 開発・検証用に、環境変数 RGBJW_DATA_DIR があればそちらを使う。
    /// </summary>
    public static class AppDataPaths
    {
        public const string DataDirEnvironmentVariable = "RGBJW_DATA_DIR";

        public static string DataDirectory
        {
            get
            {
                string? fromEnv = Environment.GetEnvironmentVariable(DataDirEnvironmentVariable);
                string dir = string.IsNullOrWhiteSpace(fromEnv)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RGBJW")
                    : fromEnv.Trim();
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string SqliteFile => Path.Combine(DataDirectory, "jwdata.db");
        public static string BackupDirectory => Path.Combine(DataDirectory, "backup");
        public static string ConfigFile => Path.Combine(DataDirectory, "appconfig.json");

        /// <summary>
        /// 旧バージョン（データをプログラムのフォルダに置いていた）からの引き継ぎ。
        /// 新しい場所に無いファイルだけ、旧フォルダからコピーする（旧ファイルは消さない）。
        /// 旧フォルダの候補：このプログラムのフォルダ、Program Files の R.G.B／RGB 以下（旧インストーラーの既定の場所）。
        /// 複数あれば jwdata.db が一番新しいフォルダを使う。
        /// </summary>
        /// <returns>コピーしたファイル（ログ用）。</returns>
        public static List<string> MigrateLegacyData()
        {
            var copied = new List<string>();
            bool needDb = !File.Exists(SqliteFile);
            bool needConfig = !File.Exists(ConfigFile);
            if (!needDb && !needConfig) return copied;

            string? source = FindLegacyDirectory();
            if (source == null) return copied;

            if (needDb && File.Exists(Path.Combine(source, "jwdata.db")))
            {
                // WAL モードの残りファイルも一緒に（無ければ無視）
                foreach (var suffix in new[] { "", "-wal", "-shm" })
                {
                    string from = Path.Combine(source, "jwdata.db" + suffix);
                    if (!File.Exists(from)) continue;
                    File.Copy(from, SqliteFile + suffix, overwrite: false);
                    copied.Add(from);
                }
            }
            if (needConfig && File.Exists(Path.Combine(source, "appconfig.json")))
            {
                File.Copy(Path.Combine(source, "appconfig.json"), ConfigFile, overwrite: false);
                copied.Add(Path.Combine(source, "appconfig.json"));
            }
            return copied;
        }

        private static string? FindLegacyDirectory()
        {
            static bool HasData(string dir) =>
                File.Exists(Path.Combine(dir, "jwdata.db")) || File.Exists(Path.Combine(dir, "appconfig.json"));

            string self = AppContext.BaseDirectory;
            if (!string.Equals(Path.GetFullPath(self).TrimEnd('\\'), Path.GetFullPath(DataDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                && HasData(self))
                return self;

            var candidates = new List<string>();
            foreach (var programFiles in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     }.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (var maker in new[] { "R.G.B", "RGB" })
                {
                    string root = Path.Combine(programFiles, maker);
                    if (!Directory.Exists(root)) continue;
                    try
                    {
                        candidates.AddRange(Directory.GetDirectories(root).Where(HasData));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // 読めないフォルダは候補にしない
                    }
                }
            }
            return candidates
                .OrderByDescending(d => File.Exists(Path.Combine(d, "jwdata.db")) ? File.GetLastWriteTimeUtc(Path.Combine(d, "jwdata.db")) : DateTime.MinValue)
                .FirstOrDefault();
        }
    }
}
