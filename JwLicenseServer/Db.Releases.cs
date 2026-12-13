using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace JwLicenseServer;

/// <summary>更新渠道。beta 的设备能收到 stable 和 beta 两个渠道发布的版本。</summary>
public static class UpdateChannels
{
    public const string Stable = "stable";
    public const string Beta = "beta";
    public static bool IsValid(string? s) => s is Stable or Beta;

    /// <summary>该渠道的设备能看到哪些渠道发布的版本。</summary>
    public static string[] Visible(string channel) => channel == Beta ? new[] { Stable, Beta } : new[] { Stable };
}

public static class ReleaseStatus
{
    public const string Draft = "draft";
    public const string Published = "published";
    public const string Withdrawn = "withdrawn";
}

/// <param name="Type">Full / Delta（Velopack 更新包）、Setup（安装程序）、Portable（免安装 zip）。</param>
public sealed record ReleaseFile(string Name, string Type, long Size, string Sha1, string Sha256);

public sealed record Release(long Id, string Version, string PackageId, string Channel, string Status, bool Mandatory,
    string Notes, ReleaseFile[] Files, string UploadedAt, string UploadedBy, string PublishedAt);

/// <summary>2026年12月13日 安装包版本（releases 表）。文件本身由 ReleaseStore 存放在 DataDir/releases/&lt;版本&gt;/。</summary>
public sealed partial class Db
{
    private static readonly JsonSerializerOptions FilesJson = new(JsonSerializerDefaults.Web);

    private static void InitReleases(SqliteConnection c)
    {
        Exec(c, @"
CREATE TABLE IF NOT EXISTS releases(
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  version TEXT NOT NULL UNIQUE,
  package_id TEXT NOT NULL,
  channel TEXT NOT NULL DEFAULT 'beta',
  status TEXT NOT NULL DEFAULT 'draft',
  mandatory INTEGER NOT NULL DEFAULT 0,
  notes TEXT NOT NULL DEFAULT '',
  files TEXT NOT NULL,
  uploaded_at TEXT NOT NULL,
  uploaded_by TEXT NOT NULL DEFAULT '',
  published_at TEXT NOT NULL DEFAULT '');");

        // 旧数据库：devices 表补上更新渠道列
        bool hasChannel = false;
        using (var info = Cmd(c, "PRAGMA table_info(devices)"))
        using (var r = info.ExecuteReader())
            while (r.Read()) hasChannel |= r.GetString(1) == "update_channel";
        if (!hasChannel)
            Exec(c, "ALTER TABLE devices ADD COLUMN update_channel TEXT NOT NULL DEFAULT 'stable'");
    }

    private const string ReleaseSelect =
        "SELECT id, version, package_id, channel, status, mandatory, notes, files, uploaded_at, uploaded_by, published_at FROM releases";

    private static Release ReadRelease(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt64(5) != 0, r.GetString(6),
        JsonSerializer.Deserialize<ReleaseFile[]>(r.GetString(7), FilesJson) ?? Array.Empty<ReleaseFile>(),
        r.GetString(8), r.GetString(9), r.GetString(10));

    /// <summary>全部版本，新版本在前。</summary>
    public List<Release> GetReleases()
    {
        using var c = Open();
        using var cmd = Cmd(c, ReleaseSelect);
        using var r = cmd.ExecuteReader();
        var list = new List<Release>();
        while (r.Read()) list.Add(ReadRelease(r));
        list.Sort((a, b) => ReleaseVersion.Compare(b.Version, a.Version));
        return list;
    }

    public Release? GetRelease(long id) => GetReleases().FirstOrDefault(x => x.Id == id);

    /// <summary>某渠道的设备能收到的已发布版本，新版本在前。</summary>
    public List<Release> GetPublishedReleases(string channel)
    {
        var visible = UpdateChannels.Visible(channel);
        return GetReleases().Where(x => x.Status == ReleaseStatus.Published && visible.Contains(x.Channel)).ToList();
    }

    /// <summary>设备的更新渠道和状态（没登记过的设备 = null）。</summary>
    public (string Channel, string Status)? GetDeviceUpdateInfo(string machineId)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT update_channel, status FROM devices WHERE machine_id = @m", ("@m", machineId));
        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.GetString(0), r.GetString(1)) : null;
    }

    /// <summary>各版本上报的设备数（按 checkin 时报告的版本号）。</summary>
    public Dictionary<string, long> GetDeviceCountsByVersion()
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT app_version, COUNT(*) FROM devices GROUP BY app_version");
        using var r = cmd.ExecuteReader();
        var map = new Dictionary<string, long>();
        while (r.Read())
        {
            string v = ReleaseVersion.Normalize(r.GetString(0));
            map[v] = map.GetValueOrDefault(v) + r.GetInt64(1);
        }
        return map;
    }

    public long InsertRelease(string version, string packageId, ReleaseFile[] files, string notes, string uploadedBy)
    {
        using var c = Open();
        using var cmd = Cmd(c, @"INSERT INTO releases(version, package_id, files, notes, uploaded_at, uploaded_by)
                VALUES(@v, @p, @f, @n, @t, @u); SELECT last_insert_rowid();",
            ("@v", version), ("@p", packageId), ("@f", JsonSerializer.Serialize(files, FilesJson)), ("@n", notes), ("@t", Now()), ("@u", uploadedBy));
        long id = (long)cmd.ExecuteScalar()!;
        AddEvent(c, "", "release", $"上传 {version}（{uploadedBy}）：{string.Join(", ", files.Select(f => f.Name))}");
        return id;
    }

    public string? UpdateRelease(long id, string? channel, bool mandatory, string? notes)
    {
        if (!UpdateChannels.IsValid(channel)) return "渠道无效";
        notes = (notes ?? "").Trim();
        if (notes.Length > 4000) return "更新说明不超过 4000 字";
        using var c = Open();
        using var cmd = Cmd(c, "UPDATE releases SET channel = @c, mandatory = @m, notes = @n WHERE id = @id",
            ("@c", channel), ("@m", mandatory ? 1 : 0), ("@n", notes), ("@id", id));
        if (cmd.ExecuteNonQuery() == 0) return "版本不存在";
        AddEvent(c, "", "release", $"修改 id={id} 渠道={channel} 强制={(mandatory ? "是" : "否")}");
        return null;
    }

    public string? SetReleaseStatus(long id, string status)
    {
        var rel = GetRelease(id);
        if (rel == null) return "版本不存在";
        if (status == ReleaseStatus.Published && !rel.Files.Any(f => f.Type == "Full")) return "缺少 full 更新包，不能发布";
        using var c = Open();
        using var cmd = Cmd(c, "UPDATE releases SET status = @s, published_at = CASE WHEN @s = 'published' THEN @t ELSE published_at END WHERE id = @id",
            ("@s", status), ("@t", Now()), ("@id", id));
        cmd.ExecuteNonQuery();
        AddEvent(c, "", "release", $"{(status == ReleaseStatus.Published ? "发布" : "撤回")} {rel.Version}（{rel.Channel}）");
        return null;
    }

    public void DeleteRelease(long id, string version)
    {
        using var c = Open();
        using var cmd = Cmd(c, "DELETE FROM releases WHERE id = @id", ("@id", id));
        cmd.ExecuteNonQuery();
        AddEvent(c, "", "release", $"删除 {version}");
    }
}

/// <summary>版本号：只接受 x.y.z（Velopack 要求 SemVer，渠道用 stable/beta 区分，不用预发布后缀）。</summary>
public static class ReleaseVersion
{
    public static bool TryParse(string? s, out Version version)
    {
        version = new Version(0, 0, 0);
        if (s == null || !System.Text.RegularExpressions.Regex.IsMatch(s, @"^\d{1,5}\.\d{1,5}\.\d{1,5}$")) return false;
        version = Version.Parse(s);
        return true;
    }

    public static int Compare(string a, string b)
    {
        bool okA = Version.TryParse(Normalize(a), out var va), okB = Version.TryParse(Normalize(b), out var vb);
        if (okA && okB) return va!.CompareTo(vb);
        return okA.CompareTo(okB);
    }

    /// <summary>程序集版本 1.4.0.0 → 1.4.0（客户端 checkin 报告的是 4 段的程序集版本）。</summary>
    public static string Normalize(string v)
    {
        v = (v ?? "").Trim();
        return Version.TryParse(v, out var parsed) && parsed.Revision <= 0 && parsed.Build >= 0 ? $"{parsed.Major}.{parsed.Minor}.{parsed.Build}" : v;
    }
}
