using System.IO.Compression;
using System.Text.Json;
using JwSharedConfig;
using JwSharedConfig.Config;
using Microsoft.Data.Sqlite;

namespace JwData
{
    /// <summary>
    /// 2026年12月19日 サポート用のデータ一式（zip）の作成と取り込み。
    ///   manifest.json … 取得日時・バージョン・データベースの種類
    ///   jwdata.db     … 業務データ全体（DatabaseSnapshot）
    ///   settings.json … 解析・出力の設定だけ（CSV・解析・穴・連結。接続先やパスワード、フォルダは入れない）
    ///   drawings/階ID/ファイル名.jww … 取り込んだ図面の控え（指定したときだけ）
    /// 取り込みは verify\ の新しいフォルダへ行い、通常のデータには触れない。
    /// </summary>
    public static class SupportPackage
    {
        private const int KeepVerifyData = 3;
        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

        public static void Build(JwDataContext source, string zipFile, bool includeDrawings, string appVersion, string database)
        {
            string db = zipFile + ".db";
            try
            {
                DatabaseSnapshot.Export(source, db);
                File.Delete(zipFile);
                using var zip = ZipFile.Open(zipFile, ZipArchiveMode.Create);
                WriteJson(zip, "manifest.json", new { capturedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"), appVersion, database });
                var current = AppConfigManager.Current;
                WriteJson(zip, "settings.json", new
                {
                    current.Csv, current.Parse, current.HoleRules, current.LianjieOffsets,
                }, new JsonSerializerOptions { WriteIndented = true });
                zip.CreateEntryFromFile(db, "jwdata.db", CompressionLevel.Optimal);
                if (includeDrawings)
                    foreach (var (floorId, file) in DrawingArchive.FindAll(FloorIds(db)))
                        zip.CreateEntryFromFile(file, $"drawings/{floorId}/{Path.GetFileName(file)}", CompressionLevel.Optimal);
            }
            finally { File.Delete(db); }
        }

        private static void WriteJson(ZipArchive zip, string name, object value, JsonSerializerOptions? options = null)
        {
            using var s = zip.CreateEntry(name).Open();
            JsonSerializer.Serialize(s, value, options ?? Json);
        }

        private static HashSet<string> FloorIds(string db)
        {
            using var c = new SqliteConnection(DatabaseSnapshot.Unpooled(db));
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT Id FROM JwProjectSubDatas";
            using var r = cmd.ExecuteReader();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (r.Read()) ids.Add(r.GetString(0));
            return ids;
        }

        /// <summary>取り込む（切り替えはまだしない）。内容が使えないときは例外。</summary>
        public static AppDataPaths.VerifyInfo Import(string zipFile, string source)
        {
            string dir = Path.Combine(AppDataPaths.VerifyRoot, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}");
            Directory.CreateDirectory(dir);
            try
            {
                string captured = "";
                var config = new AppConfig();
                using (var zip = ZipFile.OpenRead(zipFile))
                {
                    var db = zip.GetEntry("jwdata.db") ?? throw new InvalidDataException("jwdata.db がありません");
                    db.ExtractToFile(Path.Combine(dir, "jwdata.db"));
                    if (zip.GetEntry("manifest.json") is { } m)
                    {
                        using var s = m.Open();
                        using var doc = JsonDocument.Parse(s);
                        if (doc.RootElement.TryGetProperty("capturedAt", out var t)) captured = t.GetString() ?? "";
                    }
                    if (zip.GetEntry("settings.json") is { } set)
                    {
                        using var s = set.Open();
                        if (JsonSerializer.Deserialize<AppConfig>(s) is { } from)
                        {
                            config.Csv = from.Csv ?? config.Csv;
                            config.Parse = from.Parse ?? config.Parse;
                            config.HoleRules = from.HoleRules ?? config.HoleRules;
                            config.LianjieOffsets = from.LianjieOffsets ?? config.LianjieOffsets;
                        }
                    }
                    string drawings = Path.Combine(dir, "drawings");
                    foreach (var e in zip.Entries)
                    {
                        var parts = e.FullName.Split('/');
                        if (parts.Length != 3 || parts[0] != "drawings" || !Guid.TryParse(parts[1], out _)
                            || !parts[2].EndsWith(".jww", StringComparison.OrdinalIgnoreCase)
                            || parts[2].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                        Directory.CreateDirectory(Path.Combine(drawings, parts[1]));
                        e.ExtractToFile(Path.Combine(drawings, parts[1], parts[2]));
                    }
                }

                var check = SqliteDatabase.Check(Path.Combine(dir, "jwdata.db"));
                // Check の接続がプールに残るとフォルダを消せない（他の接続には影響しない）
                using (var c = new SqliteConnection($"Data Source={Path.Combine(dir, "jwdata.db")}")) SqliteConnection.ClearPool(c);
                if (check.Status == SqliteDatabase.Status.NewerThanApp)
                    throw new InvalidDataException("データの方が新しいバージョンです。先にプログラムを更新してください（客户端版本较旧，请先更新）");
                if (check.Status is SqliteDatabase.Status.NoMigrationHistory or SqliteDatabase.Status.DatabaseMissing)
                    throw new InvalidDataException("データベースの形式が正しくありません（数据库格式不正确）");

                // 出力先も検証データのフォルダの中にする（同じ名前の工事があっても、通常の出力を上書きしない）
                config.Ui.ExportRoot = Path.Combine(dir, "出力");
                Directory.CreateDirectory(config.Ui.ExportRoot);
                new JsonConfigProvider(Path.Combine(dir, "appconfig.json")).Save(config);

                var info = new AppDataPaths.VerifyInfo(dir, source, captured);
                File.WriteAllText(Path.Combine(dir, AppDataPaths.VerifyInfoFile), JsonSerializer.Serialize(info));
                DeleteOld(dir);
                return info;
            }
            catch
            {
                try { Directory.Delete(dir, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 残っても害はない（verify-info.json が無いので一覧に出ない） */ }
                throw;
            }
        }

        /// <summary>古い検証データを消す（使用中のものと新しい 3 つは残す）。</summary>
        private static void DeleteOld(string added)
        {
            foreach (var old in AppDataPaths.ListVerifyData().Skip(KeepVerifyData))
            {
                if (old.Directory == added || old.Directory == AppDataPaths.Verify?.Directory) continue;
                try { Directory.Delete(old.Directory, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 次回 */ }
            }
        }
    }

    /// <summary>
    /// 2026年12月19日 取り込んだ図面（JWW）の控え：データフォルダ\drawings\階ID\元のファイル名。
    /// 解析の問題を再現するために残す（データベースには解析の結果しか無い）。合計が 1 GB を超えたら古いものから消す。
    /// </summary>
    public static class DrawingArchive
    {
        private const long MaxTotalBytes = 1024L * 1024 * 1024;

        public static void Save(string floorId, string path)
        {
            if (!Guid.TryParse(floorId, out _)) return;
            string dir = Path.Combine(AppDataPaths.DrawingDirectory, floorId);
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, Path.GetFileName(path));
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return;
            File.Copy(path, target, overwrite: true);
            File.SetAttributes(target, FileAttributes.Normal);
            Directory.SetLastWriteTime(dir, DateTime.Now);

            long total = 0;
            foreach (var d in new DirectoryInfo(AppDataPaths.DrawingDirectory).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc))
            {
                total += d.GetFiles().Sum(f => f.Length);
                if (total > MaxTotalBytes && !d.Name.Equals(floorId, StringComparison.OrdinalIgnoreCase)) d.Delete(recursive: true);
            }
        }

        /// <summary>指定した階の図面の控え。</summary>
        public static IEnumerable<(string FloorId, string File)> FindAll(IReadOnlySet<string> floorIds)
        {
            if (!Directory.Exists(AppDataPaths.DrawingDirectory)) yield break;
            foreach (var d in Directory.GetDirectories(AppDataPaths.DrawingDirectory))
            {
                string id = Path.GetFileName(d);
                if (!floorIds.Contains(id)) continue;
                foreach (var f in Directory.GetFiles(d, "*.jww")) yield return (id, f);
            }
        }
    }
}
