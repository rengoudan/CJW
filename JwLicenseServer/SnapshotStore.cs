using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace JwLicenseServer;

/// <summary>
/// 2026年12月19日 快照文件。DataDir/snapshots/&lt;id&gt;/package.zip（原样，用于推送・下载）和 data.db（解压出来，用于在管理页面查看）。
/// zip 里：manifest.json、jwdata.db（SQLite，表结构同客户端）、settings.json、drawings/&lt;楼层 id&gt;/&lt;文件名&gt;.jww。
/// 内容来自客户端：只读打开，查询不依赖 SpatiaLite。
/// </summary>
public sealed class SnapshotStore
{
    public const int MaxChunk = 8 * 1024 * 1024;
    private const long MaxDatabase = 4L * 1024 * 1024 * 1024;
    private readonly Db _db;
    private readonly string _root;
    private readonly long _maxPackage;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SnapshotStore(Db db, string dataDir, long maxPackage)
    {
        _db = db;
        _maxPackage = maxPackage;
        _root = Path.Combine(dataDir, "snapshots");
        Directory.CreateDirectory(_root);
    }

    private string Dir(string id) => Db.IsGuid(id) ? Path.Combine(_root, id) : throw new ArgumentException("invalid id");
    private string PartFile(string id) => Path.Combine(Dir(id), "package.part");
    public string PackageFile(string id) => Path.Combine(Dir(id), "package.zip");
    private string DatabaseFile(string id) => Path.Combine(Dir(id), "data.db");

    /// <summary>接收一块。offset 必须等于已收到的长度，不一致时返回现在的长度，客户端从那里继续传。</summary>
    public async Task<(long Received, bool Done, string? Error)> AppendAsync(Snapshot s, long offset, long total, string sha256, Stream body, CancellationToken ct)
    {
        if (total <= 0 || total > _maxPackage) return (0, false, $"数据包超过 {_maxPackage / 1024 / 1024} MB");
        // 先在锁外收完这一块，慢的客户端不会挡住别的设备
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int n;
        while ((n = await body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + n > MaxChunk) return (0, false, "块大小不正确");
            buffer.Write(chunk, 0, n);
        }
        await _gate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(Dir(s.Id));
            string part = PartFile(s.Id);
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            // 客户端重新打了包（重启过）：内容不同，从头开始
            if (have > 0 && (s.Sha256 != sha256 || s.Size != total)) { File.Delete(part); have = 0; }
            if (offset != have) { _db.SetSnapshotProgress(s.Id, total, have, sha256); return (have, false, null); }
            if (have + buffer.Length > total) return (have, false, "块大小不正确");

            await using (var f = new FileStream(part, FileMode.Append, FileAccess.Write))
                buffer.WriteTo(f);
            have += buffer.Length;
            _db.SetSnapshotProgress(s.Id, total, have, sha256);
            if (have < total) return (have, false, null);

            string? error = Finish(s.Id, sha256);
            if (error != null)
            {
                _db.EndSnapshot(s.Id, "failed", error);
                DeleteFiles(s.Id);
                return (have, false, error);
            }
            Purge(s.MachineId);
            return (have, true, null);
        }
        finally { _gate.Release(); }
    }

    private string? Finish(string id, string sha256)
    {
        string part = PartFile(id);
        using (var f = File.OpenRead(part))
            if (!Convert.ToHexString(SHA256.HashData(f)).Equals(sha256, StringComparison.OrdinalIgnoreCase)) return "校验失败（SHA-256 不一致）";
        try
        {
            string captured, version, database;
            using (var zip = ZipFile.OpenRead(part))
            {
                var entry = zip.GetEntry("jwdata.db") ?? throw new InvalidDataException("没有 jwdata.db");
                if (entry.Length > MaxDatabase) throw new InvalidDataException("数据库过大");
                entry.ExtractToFile(DatabaseFile(id), overwrite: true);
                var manifest = zip.GetEntry("manifest.json") ?? throw new InvalidDataException("没有 manifest.json");
                using var ms = manifest.Open();
                using var doc = JsonDocument.Parse(ms);
                string Get(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                (captured, version, database) = (Get("capturedAt"), Get("appVersion"), Get("database"));
            }
            using (var c = OpenSnapshot(id))
            using (var cmd = c.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM JwProjectMainDatas";
                cmd.ExecuteScalar();
            }
            File.Move(part, PackageFile(id), overwrite: true);
            return _db.CompleteSnapshot(id, captured, version, database) ? null : "抓取已取消";
        }
        catch (Exception ex) when (ex is InvalidDataException or SqliteException or JsonException or IOException)
        {
            return "数据包无效：" + ex.Message;
        }
    }

    public void Delete(Snapshot s, string reason)
    {
        _db.DeleteSnapshotRow(s, reason);
        DeleteFiles(s.Id);
    }

    public void DeleteDevice(string machineId)
    {
        foreach (var s in _db.GetSnapshots(machineId)) Delete(s, "设备已删除");
    }

    public void DeleteFiles(string id)
    {
        try { if (Directory.Exists(Dir(id))) Directory.Delete(Dir(id), recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* 正在下载：PurgeAll 时再删 */ }
    }

    /// <summary>每台设备只留最近几份成功的快照。</summary>
    private void Purge(string machineId)
    {
        int keep = _db.GetPresenceSettings().SnapshotKeep;
        foreach (var s in _db.GetSnapshots(machineId).Where(s => s.Status == "ready").Skip(keep)) Delete(s, "超过保留份数");
    }

    /// <summary>删除过期的快照、没有记录的残留文件夹（启动时和每小时）。</summary>
    public void PurgeAll()
    {
        var settings = _db.GetPresenceSettings();
        string before = DateTimeOffset.UtcNow.AddDays(-settings.SnapshotDays).ToString("yyyy-MM-ddTHH:mm:ssZ");
        // 先列文件夹再查记录：反过来的话，中间新建的抓取会被当成残留删掉
        var dirs = Directory.GetDirectories(_root).Select(d => Path.GetFileName(d)!).Where(Db.IsGuid).ToList();
        foreach (var g in _db.GetAllSnapshots().GroupBy(s => s.MachineId))
        {
            int ready = 0;
            foreach (var s in g)
                if (string.CompareOrdinal(s.RequestedAt, before) < 0 || (s.Status == "ready" && ++ready > settings.SnapshotKeep))
                    Delete(s, "过期");
        }
        var live = _db.GetAllSnapshots().Where(s => s.Status is "ready" or "requested" or "uploading").Select(s => s.Id).ToHashSet();
        foreach (var id in dirs)
            if (!live.Contains(id)) DeleteFiles(id);
    }

    // ───────── 查看 ─────────

    private SqliteConnection OpenSnapshot(string id)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabaseFile(id), Mode = SqliteOpenMode.ReadOnly, Pooling = false,
        }.ToString());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA trusted_schema = OFF; PRAGMA cell_size_check = ON;";
        cmd.ExecuteNonQuery();
        return c;
    }

    /// <summary>SELECT 的结果转成字典列表。客户端旧版本没有的列返回 null。</summary>
    private static List<Dictionary<string, object?>> Query(SqliteConnection c, string table, string[] columns, string tail = "", params (string, object)[] args)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var info = c.CreateCommand())
        {
            info.CommandText = $"PRAGMA table_info({table})";
            using var ir = info.ExecuteReader();
            while (ir.Read()) existing.Add(ir.GetString(1));
        }
        if (existing.Count == 0) return new();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT " + string.Join(", ", columns.Select(n => existing.Contains(n) ? n : "NULL AS " + n)) + $" FROM {table} {tail}";
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        using var r = cmd.ExecuteReader();
        var list = new List<Dictionary<string, object?>>();
        while (r.Read())
        {
            var row = new Dictionary<string, object?>();
            for (int i = 0; i < columns.Length; i++)
                row[char.ToLowerInvariant(columns[i][0]) + columns[i][1..]] = r.IsDBNull(i) ? null : r.GetValue(i);
            list.Add(row);
        }
        return list;
    }

    private static readonly string[] CustomerColumns = { "Id", "CompanyName", "CompanyAddress", "Contact", "Telephone", "CreationTime" };
    private static readonly string[] ProjectColumns = { "Id", "ProjectName", "JwCustomerDataId", "SiteAddress", "ProjectStatus", "FloorQuantity", "ParsedQuantity", "CreationTime" };
    private static readonly string[] FloorColumns = { "Id", "FloorName", "JwProjectMainDataId", "BeamCount", "PillarCount", "ExportCount", "CreationTime" };
    private static readonly string[] BeamColumns = { "Id", "BeamCode", "InitialBeamCode", "GongQu", "DirectionType", "WidthType", "Length", "XXLength",
        "StartTelosType", "EndTelosType", "StartCenter", "EndCenter", "BeamXHName", "HasCsv", "HasDroppedGExtraHole" };
    private static readonly string[] HoleColumns = { "Id", "JwBeamDataId", "HoleType", "FirstCreateFrom", "HasTop", "HasCenter", "HasBottom", "KongNum", "IsStart", "IsEnd", "PairPitch" };

    public object GetProjects(string id)
    {
        using var c = OpenSnapshot(id);
        var drawings = new Dictionary<string, List<string>>();
        using (var zip = ZipFile.OpenRead(PackageFile(id)))
            foreach (var e in zip.Entries)
            {
                var parts = e.FullName.Split('/');
                if (parts.Length != 3 || parts[0] != "drawings" || parts[2].Length == 0) continue;
                if (!drawings.TryGetValue(parts[1], out var l)) drawings[parts[1]] = l = new();
                l.Add(parts[2]);
            }
        return new
        {
            customers = Query(c, "JwCustomerDatas", CustomerColumns, "ORDER BY Id"),
            projects = Query(c, "JwProjectMainDatas", ProjectColumns, "ORDER BY Id DESC"),
            floors = Query(c, "JwProjectSubDatas", FloorColumns, "ORDER BY rowid"),
            drawings,
        };
    }

    public object GetFloor(string id, string floorId)
    {
        using var c = OpenSnapshot(id);
        return new
        {
            beams = Query(c, "JwBeamDatas", BeamColumns, "WHERE JwProjectSubDataId = @f ORDER BY BeamCode, rowid", ("@f", floorId)),
            holes = Query(c, "JwHoleDatas", HoleColumns, "WHERE JwBeamDataId IN (SELECT Id FROM JwBeamDatas WHERE JwProjectSubDataId = @f) ORDER BY rowid", ("@f", floorId)),
        };
    }
}
