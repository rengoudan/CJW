using Microsoft.Data.Sqlite;

namespace JwLicenseServer;

public static class DeviceStatus
{
    public const string Allowed = "allowed";
    public const string Revoked = "revoked";
    public const string Pending = "pending";
    public static bool IsValid(string? s) => s is Allowed or Revoked or Pending;
}

/// <summary>功能标识（与客户端 JwLicense/Features.cs 相同）。</summary>
public static class Features
{
    public static readonly (string Id, string Name)[] All =
    {
        ("parse", "图纸导入・解析"),
        ("csv", "梁制造CSV"),
        ("batch", "批量输出"),
        ("3d", "3D 显示"),
        ("color", "颜色自动推定"),
    };

    public static string[] Normalize(IEnumerable<string>? features) =>
        All.Select(f => f.Id).Where(id => features != null && features.Contains(id)).ToArray();
}

public sealed record Level(long Id, string Name, string[] Features);

public sealed record Device(long Id, string MachineId, string Status, long LevelId, string LevelName, string Note,
    string MachineName, string UserName, string AppVersion, string Os, string FirstIp, string LastIp,
    string FirstSeen, string LastSeen, long Checkins, string UpdateChannel);

public sealed record Settings(string NewDeviceStatus, long DefaultLevelId, int TokenDays, int RefreshMinutes);

public sealed record EventRow(long Id, string Time, string MachineId, string Action, string Detail);

/// <summary>2026年12月8日 SQLite 存储（设备・级别・设置・操作记录）。每次调用开一个连接。</summary>
public sealed partial class Db
{
    private readonly string _connectionString;

    public Db(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = file, ForeignKeys = true, Pooling = false }.ToString();
        Init();
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        return c;
    }

    private static SqliteCommand Cmd(SqliteConnection c, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = Cmd(c, sql);
        cmd.ExecuteNonQuery();
    }

    private static string Now() => DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

    private void Init()
    {
        using var c = Open();
        using (var cmd = Cmd(c, @"
PRAGMA journal_mode=WAL;
CREATE TABLE IF NOT EXISTS levels(
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  name TEXT NOT NULL UNIQUE,
  features TEXT NOT NULL DEFAULT '');
CREATE TABLE IF NOT EXISTS devices(
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  machine_id TEXT NOT NULL UNIQUE,
  status TEXT NOT NULL,
  level_id INTEGER NOT NULL REFERENCES levels(id),
  note TEXT NOT NULL DEFAULT '',
  machine_name TEXT NOT NULL DEFAULT '',
  user_name TEXT NOT NULL DEFAULT '',
  app_version TEXT NOT NULL DEFAULT '',
  os TEXT NOT NULL DEFAULT '',
  first_ip TEXT NOT NULL DEFAULT '',
  last_ip TEXT NOT NULL DEFAULT '',
  first_seen TEXT NOT NULL,
  last_seen TEXT NOT NULL,
  checkins INTEGER NOT NULL DEFAULT 0);
CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS events(
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  time TEXT NOT NULL,
  machine_id TEXT NOT NULL DEFAULT '',
  action TEXT NOT NULL,
  detail TEXT NOT NULL DEFAULT '');"))
            cmd.ExecuteNonQuery();
        InitReleases(c);
        InitErrors(c);
        InitPresence(c);
        InitSnapshots(c);

        using (var count = Cmd(c, "SELECT COUNT(*) FROM levels"))
        {
            if ((long)count.ExecuteScalar()! == 0)
            {
                long full = InsertLevel(c, "完整版", Features.All.Select(f => f.Id));
                InsertLevel(c, "标准版", new[] { "parse", "csv", "batch" });
                InsertLevel(c, "基础版", new[] { "parse", "csv" });
                SetSetting(c, "default_level_id", full.ToString());
                SetSetting(c, "new_device_status", DeviceStatus.Allowed);
                SetSetting(c, "token_days", "7");
                SetSetting(c, "refresh_minutes", "60");
            }
        }
    }

    private static long InsertLevel(SqliteConnection c, string name, IEnumerable<string> features)
    {
        using var cmd = Cmd(c, "INSERT INTO levels(name, features) VALUES(@n, @f); SELECT last_insert_rowid();",
            ("@n", name), ("@f", string.Join(",", Features.Normalize(features))));
        return (long)cmd.ExecuteScalar()!;
    }

    private static void SetSetting(SqliteConnection c, string key, string value)
    {
        using var cmd = Cmd(c, "INSERT INTO settings(key, value) VALUES(@k, @v) ON CONFLICT(key) DO UPDATE SET value = excluded.value",
            ("@k", key), ("@v", value));
        cmd.ExecuteNonQuery();
    }

    private static void AddEvent(SqliteConnection c, string machineId, string action, string detail)
    {
        using var cmd = Cmd(c, "INSERT INTO events(time, machine_id, action, detail) VALUES(@t, @m, @a, @d)",
            ("@t", Now()), ("@m", machineId), ("@a", action), ("@d", detail));
        cmd.ExecuteNonQuery();
    }

    // ───────── 设置 ─────────

    public Settings GetSettings()
    {
        using var c = Open();
        return GetSettings(c);
    }

    private static Settings GetSettings(SqliteConnection c)
    {
        var map = new Dictionary<string, string>();
        using (var cmd = Cmd(c, "SELECT key, value FROM settings"))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) map[r.GetString(0)] = r.GetString(1);

        long defaultLevel = long.TryParse(map.GetValueOrDefault("default_level_id"), out var l) ? l : 0;
        using (var check = Cmd(c, "SELECT COUNT(*) FROM levels WHERE id = @id", ("@id", defaultLevel)))
        {
            if ((long)check.ExecuteScalar()! == 0)
            {
                using var first = Cmd(c, "SELECT id FROM levels ORDER BY id LIMIT 1");
                defaultLevel = (long)first.ExecuteScalar()!;
            }
        }
        string status = map.GetValueOrDefault("new_device_status") ?? DeviceStatus.Allowed;
        if (status != DeviceStatus.Pending) status = DeviceStatus.Allowed;
        int days = int.TryParse(map.GetValueOrDefault("token_days"), out var d) ? d : 7;
        int refresh = int.TryParse(map.GetValueOrDefault("refresh_minutes"), out var m) ? m : 60;
        return new Settings(status, defaultLevel, Math.Clamp(days, 1, 90), Math.Clamp(refresh, 1, 1440));
    }

    /// <returns>错误信息（null = 成功）。</returns>
    public string? SaveSettings(Settings s)
    {
        if (s.NewDeviceStatus is not (DeviceStatus.Allowed or DeviceStatus.Pending)) return "新设备默认状态无效";
        if (s.TokenDays is < 1 or > 90) return "离线可用天数应在 1〜90 之间";
        if (s.RefreshMinutes is < 1 or > 1440) return "刷新间隔应在 1〜1440 分钟之间";
        using var c = Open();
        using (var check = Cmd(c, "SELECT COUNT(*) FROM levels WHERE id = @id", ("@id", s.DefaultLevelId)))
            if ((long)check.ExecuteScalar()! == 0) return "默认级别不存在";
        Exec(c, "BEGIN IMMEDIATE"); // 出错时连接关闭即回滚（未使用连接池）
        SetSetting(c, "new_device_status", s.NewDeviceStatus);
        SetSetting(c, "default_level_id", s.DefaultLevelId.ToString());
        SetSetting(c, "token_days", s.TokenDays.ToString());
        SetSetting(c, "refresh_minutes", s.RefreshMinutes.ToString());
        AddEvent(c, "", "settings", $"新设备={s.NewDeviceStatus} 默认级别={s.DefaultLevelId} 离线天数={s.TokenDays} 刷新分钟={s.RefreshMinutes}");
        Exec(c, "COMMIT");
        return null;
    }

    // ───────── 级别 ─────────

    public List<Level> GetLevels()
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT id, name, features FROM levels ORDER BY id");
        using var r = cmd.ExecuteReader();
        var list = new List<Level>();
        while (r.Read()) list.Add(new Level(r.GetInt64(0), r.GetString(1), SplitFeatures(r.GetString(2))));
        return list;
    }

    private static string[] SplitFeatures(string s) =>
        Features.Normalize(s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public string? SaveLevel(long? id, string? name, IEnumerable<string>? features)
    {
        name = (name ?? "").Trim();
        if (name.Length is 0 or > 40) return "级别名称不能为空，且不超过 40 字";
        string f = string.Join(",", Features.Normalize(features));
        using var c = Open();
        try
        {
            if (id == null)
            {
                using var cmd = Cmd(c, "INSERT INTO levels(name, features) VALUES(@n, @f)", ("@n", name), ("@f", f));
                cmd.ExecuteNonQuery();
            }
            else
            {
                using var cmd = Cmd(c, "UPDATE levels SET name = @n, features = @f WHERE id = @id", ("@n", name), ("@f", f), ("@id", id));
                if (cmd.ExecuteNonQuery() == 0) return "级别不存在";
            }
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return "已有同名的级别";
        }
        AddEvent(c, "", "level", $"{(id == null ? "新增" : "修改")} {name} = {f}");
        return null;
    }

    public string? DeleteLevel(long id)
    {
        using var c = Open();
        using (var used = Cmd(c, "SELECT COUNT(*) FROM devices WHERE level_id = @id", ("@id", id)))
        {
            long n = (long)used.ExecuteScalar()!;
            if (n > 0) return $"还有 {n} 台设备在使用该级别，请先把它们改到其他级别";
        }
        if (GetSettings(c).DefaultLevelId == id) return "该级别是新设备的默认级别，请先在设置中更换默认级别";
        using var cmd = Cmd(c, "DELETE FROM levels WHERE id = @id", ("@id", id));
        if (cmd.ExecuteNonQuery() == 0) return "级别不存在";
        AddEvent(c, "", "level", $"删除 id={id}");
        return null;
    }

    // ───────── 设备 ─────────

    private const string DeviceSelect = @"
SELECT d.id, d.machine_id, d.status, d.level_id, l.name, d.note, d.machine_name, d.user_name, d.app_version, d.os,
       d.first_ip, d.last_ip, d.first_seen, d.last_seen, d.checkins, l.features, d.update_channel
FROM devices d JOIN levels l ON l.id = d.level_id";

    private static Device ReadDevice(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetString(4), r.GetString(5), r.GetString(6),
        r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12), r.GetString(13), r.GetInt64(14),
        r.GetString(16));

    /// <summary>
    /// 客户端上报：没见过的机器按当前设置自动登记，见过的更新最后在线信息。返回设备和它当前级别的功能。
    /// </summary>
    public (Device Device, string[] Features, Settings Settings) Checkin(string machineId, string machineName, string userName, string appVersion, string os, string ip)
    {
        using var c = Open();
        Exec(c, "BEGIN IMMEDIATE"); // 出错时连接关闭即回滚（未使用连接池）
        var settings = GetSettings(c);
        string now = Now();

        using (var update = Cmd(c, @"UPDATE devices SET machine_name = @mn, user_name = @un, app_version = @av, os = @os,
                last_ip = @ip, last_seen = @now, checkins = checkins + 1 WHERE machine_id = @mid",
                   ("@mn", machineName), ("@un", userName), ("@av", appVersion), ("@os", os), ("@ip", ip), ("@now", now), ("@mid", machineId)))
        {
            if (update.ExecuteNonQuery() == 0)
            {
                using var insert = Cmd(c, @"INSERT INTO devices(machine_id, status, level_id, machine_name, user_name, app_version, os,
                        first_ip, last_ip, first_seen, last_seen, checkins)
                        VALUES(@mid, @st, @lv, @mn, @un, @av, @os, @ip, @ip, @now, @now, 1)",
                    ("@mid", machineId), ("@st", settings.NewDeviceStatus), ("@lv", settings.DefaultLevelId), ("@mn", machineName),
                    ("@un", userName), ("@av", appVersion), ("@os", os), ("@ip", ip), ("@now", now));
                insert.ExecuteNonQuery();
                AddEvent(c, machineId, "register", $"新设备 {machineName}\\{userName} {ip} → {settings.NewDeviceStatus}");
            }
        }

        using var select = Cmd(c, DeviceSelect + " WHERE d.machine_id = @mid", ("@mid", machineId));
        using var r = select.ExecuteReader();
        r.Read();
        var device = ReadDevice(r);
        var features = SplitFeatures(r.GetString(15));
        r.Close();
        Exec(c, "COMMIT");
        return (device, features, settings);
    }

    public List<Device> GetDevices(string? query, string? status)
    {
        using var c = Open();
        string sql = DeviceSelect + " WHERE 1 = 1";
        var args = new List<(string, object?)>();
        if (!string.IsNullOrWhiteSpace(query))
        {
            sql += @" AND (d.machine_id LIKE @q ESCAPE '\' OR d.note LIKE @q ESCAPE '\' OR d.machine_name LIKE @q ESCAPE '\'
                      OR d.user_name LIKE @q ESCAPE '\' OR d.last_ip LIKE @q ESCAPE '\')";
            args.Add(("@q", "%" + query.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%"));
        }
        if (DeviceStatus.IsValid(status))
        {
            sql += " AND d.status = @s";
            args.Add(("@s", status));
        }
        sql += " ORDER BY d.last_seen DESC LIMIT 2000";
        using var cmd = Cmd(c, sql, args.ToArray());
        using var r = cmd.ExecuteReader();
        var list = new List<Device>();
        while (r.Read()) list.Add(ReadDevice(r));
        return list;
    }

    /// <param name="updateChannel">null = 不改。</param>
    public string? UpdateDevice(long id, string? status, long? levelId, string? note, string? updateChannel = null)
    {
        if (!DeviceStatus.IsValid(status)) return "状态无效";
        if (updateChannel != null && !UpdateChannels.IsValid(updateChannel)) return "更新渠道无效";
        note = (note ?? "").Trim();
        if (note.Length > 200) return "备注不超过 200 字";
        using var c = Open();
        using (var check = Cmd(c, "SELECT COUNT(*) FROM levels WHERE id = @id", ("@id", levelId)))
            if ((long)check.ExecuteScalar()! == 0) return "级别不存在";

        string machineId, oldStatus, oldChannel;
        long oldLevel;
        using (var get = Cmd(c, "SELECT machine_id, status, level_id, update_channel FROM devices WHERE id = @id", ("@id", id)))
        using (var r = get.ExecuteReader())
        {
            if (!r.Read()) return "设备不存在";
            machineId = r.GetString(0);
            oldStatus = r.GetString(1);
            oldLevel = r.GetInt64(2);
            oldChannel = r.GetString(3);
        }
        updateChannel ??= oldChannel;
        using (var cmd = Cmd(c, "UPDATE devices SET status = @s, level_id = @l, note = @n, update_channel = @ch WHERE id = @id",
                   ("@s", status), ("@l", levelId), ("@n", note), ("@ch", updateChannel), ("@id", id)))
            cmd.ExecuteNonQuery();
        if (oldStatus != status || oldLevel != levelId)
            AddEvent(c, machineId, "device", $"状态 {oldStatus}→{status} 级别 {oldLevel}→{levelId}");
        if (oldChannel != updateChannel)
            AddEvent(c, machineId, "device", $"更新渠道 {oldChannel}→{updateChannel}");
        return null;
    }

    public string? DeleteDevice(long id)
    {
        using var c = Open();
        string? machineId;
        using (var get = Cmd(c, "SELECT machine_id FROM devices WHERE id = @id", ("@id", id)))
            machineId = get.ExecuteScalar() as string;
        if (machineId == null) return "设备不存在";
        using (var cmd = Cmd(c, "DELETE FROM devices WHERE id = @id", ("@id", id)))
            cmd.ExecuteNonQuery();
        using (var cmd = Cmd(c, "DELETE FROM device_sessions WHERE machine_id = @m", ("@m", machineId)))
            cmd.ExecuteNonQuery();
        AddEvent(c, machineId, "device", "删除记录（该设备再次上报时会按新设备登记）");
        return null;
    }

    public List<EventRow> GetEvents(int limit)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT id, time, machine_id, action, detail FROM events ORDER BY id DESC LIMIT @n", ("@n", Math.Clamp(limit, 1, 1000)));
        using var r = cmd.ExecuteReader();
        var list = new List<EventRow>();
        while (r.Read()) list.Add(new EventRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        return list;
    }
}
