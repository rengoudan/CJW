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

        /// <summary>
        /// 2026年12月19日 いま使うデータの置き場所。通常は RootDirectory、検証モード中は RootDirectory\verify\（取り込んだデータ）。
        /// データベース・設定・バックアップ・図面の控えがすべてここに入るので、検証モードは通常のデータに触れない。
        /// </summary>
        public static string DataDirectory => Verify?.Directory ?? RootDirectory;

        public static string RootDirectory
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

        #region 検証モード（サーバーから受け取ったデータで再現確認する）

        /// <param name="Directory">検証データのフォルダ。</param>
        /// <param name="Source">取得元（表示用）。</param>
        /// <param name="CapturedAt">取得日時（表示用）。</param>
        public sealed record VerifyInfo(string Directory, string Source, string CapturedAt);

        public const string VerifyInfoFile = "verify-info.json";
        public static string VerifyRoot => Path.Combine(RootDirectory, "verify");
        private static string VerifyMarker => Path.Combine(RootDirectory, "verify-mode.txt");

        // 起動中に切り替わると通常と検証のデータが混ざるので、プロセスで 1 回だけ決める（切り替えは再起動後に有効）
        private static readonly Lazy<VerifyInfo?> VerifyLazy = new(() =>
        {
            try
            {
                if (!File.Exists(VerifyMarker)) return null;
                return ReadVerifyInfo(Path.Combine(VerifyRoot, Path.GetFileName(File.ReadAllText(VerifyMarker).Trim())));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        });

        /// <summary>検証モード中なら、そのデータの情報。通常は null。</summary>
        public static VerifyInfo? Verify => VerifyLazy.Value;

        private static VerifyInfo? ReadVerifyInfo(string dir)
        {
            string file = Path.Combine(dir, VerifyInfoFile);
            if (!File.Exists(file) || !File.Exists(Path.Combine(dir, "jwdata.db"))) return null;
            try
            {
                var info = System.Text.Json.JsonSerializer.Deserialize<VerifyInfo>(File.ReadAllText(file));
                return info == null ? null : info with { Directory = dir };
            }
            catch (System.Text.Json.JsonException) { return null; }
        }

        /// <summary>取り込み済みの検証データ（新しい順）。</summary>
        public static List<VerifyInfo> ListVerifyData() =>
            !Directory.Exists(VerifyRoot) ? new()
            : Directory.GetDirectories(VerifyRoot).OrderByDescending(d => d, StringComparer.Ordinal)
                .Select(ReadVerifyInfo).OfType<VerifyInfo>().ToList();

        /// <summary>次回の起動から使うデータを決める。null = 通常のデータ。</summary>
        public static void SetNextStart(VerifyInfo? info)
        {
            if (info == null) File.Delete(VerifyMarker);
            else File.WriteAllText(VerifyMarker, Path.GetFileName(info.Directory));
        }

        #endregion

        /// <summary>2026年12月19日 取り込んだ図面（JWW）の控え。</summary>
        public static string DrawingDirectory => Path.Combine(DataDirectory, "drawings");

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
            if (Verify != null) return copied; // 検証モード中は引き継がない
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
