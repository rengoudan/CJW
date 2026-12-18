using System.Globalization;
using Microsoft.Data.Sqlite;

namespace JwLicenseServer;

/// <summary>客户端补报的一次运行（上次没能通知服务器的启动・退出）。时间是客户端时钟，由服务器按 ClientNow 换算。</summary>
public sealed record SessionIn(string? SessionId, string? StartedAt, string? EndedAt, string? Reason, string? AppVersion, GapIn[]? Gaps);

/// <param name="Kind">offline = 程序在运行但连不上服务器；sleep = 电脑睡眠。</param>
public sealed record GapIn(string? From, string? To, string? Kind);

/// <summary>POST /api/heartbeat 的请求体。</summary>
public sealed record HeartbeatRequest(string? MachineId, string? MachineName, string? UserName, string? AppVersion, string? Os,
    string? SessionId, string? ClientNow, string? StartedAt, bool Closing, bool AllowCapture, bool VerifyMode, string? Database,
    GapIn[]? Gaps, SessionIn[]? History, Dictionary<string, long>? Summary);

public sealed record SessionGap(string From, string To, string Kind);

/// <param name="State">online / exit（正常退出）/ lost（失联）/ crash（补报：异常结束）。</param>
public sealed record SessionRow(string Id, string StartedAt, string EndedAt, string State, string Ip, string AppVersion, string UserName, List<SessionGap> Gaps);

/// <param name="Supported">客户端是否支持心跳（旧版本只有「最后在线」）。</param>
public sealed record Presence(bool Online, bool Supported, string OfflineReason, bool AllowCapture, bool VerifyMode, string Database, bool IsTest);

public sealed record PresenceSettings(int RetentionDays, int SnapshotKeep, int SnapshotDays);

/// <summary>
/// 2026年12月19日 设备的在线／离线记录（device_sessions・session_gaps）。
/// 客户端每次启动程序是一条会话，运行中每分钟一次心跳。「失联」不写入数据库，按最后心跳的时间判断，
/// 同一会话再次来心跳时自动恢复在线，中间那段记为中断。
/// </summary>
public sealed partial class Db
{
    public const int HeartbeatSeconds = 60;
    private static readonly TimeSpan OnlineTimeout = TimeSpan.FromMinutes(3);
    private static readonly DateTimeOffset StartedAt = System.Diagnostics.Process.GetCurrentProcess().StartTime;
    private DateTime _lastPresencePurge = DateTime.MinValue;

    private static void InitPresence(SqliteConnection c)
    {
        Exec(c, @"
CREATE TABLE IF NOT EXISTS device_sessions(
  id TEXT PRIMARY KEY,
  machine_id TEXT NOT NULL,
  started_at TEXT NOT NULL,
  last_seen TEXT NOT NULL,
  ended_at TEXT NOT NULL DEFAULT '',
  end_reason TEXT NOT NULL DEFAULT '',
  ip TEXT NOT NULL DEFAULT '',
  app_version TEXT NOT NULL DEFAULT '',
  user_name TEXT NOT NULL DEFAULT '');
CREATE INDEX IF NOT EXISTS ix_device_sessions_machine ON device_sessions(machine_id, last_seen);
CREATE TABLE IF NOT EXISTS session_gaps(
  session_id TEXT NOT NULL,
  from_at TEXT NOT NULL,
  to_at TEXT NOT NULL,
  kind TEXT NOT NULL,
  PRIMARY KEY(session_id, from_at));");
        AddColumn(c, "devices", "is_test", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(c, "devices", "allow_capture", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(c, "devices", "verify_mode", "INTEGER NOT NULL DEFAULT 0");
        AddColumn(c, "devices", "database", "TEXT NOT NULL DEFAULT ''");
        AddColumn(c, "devices", "summary", "TEXT NOT NULL DEFAULT ''");
        AddColumn(c, "devices", "summary_at", "TEXT NOT NULL DEFAULT ''");
    }

    private static void AddColumn(SqliteConnection c, string table, string column, string definition)
    {
        using (var info = Cmd(c, $"PRAGMA table_info({table})"))
        using (var r = info.ExecuteReader())
            while (r.Read())
                if (r.GetString(1) == column) return;
        Exec(c, $"ALTER TABLE {table} ADD COLUMN {column} {definition}");
    }

    private static string Iso(DateTimeOffset t) => t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ParseTime(string? s) =>
        DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t) ? t.ToUniversalTime() : null;

    public static bool IsGuid(string? s) => Guid.TryParseExact(s, "N", out _);

    /// <summary>记录一次心跳。返回已收下的补报会话 id（客户端可以删除本地记录）。设备必须已登记。</summary>
    public List<string> SaveHeartbeat(HeartbeatRequest req, string ip)
    {
        var now = DateTimeOffset.UtcNow;
        // 客户端时钟不准时，把它报的时间平移到服务器时间
        var skew = ParseTime(req.ClientNow) is { } cn ? now - cn : TimeSpan.Zero;
        string? Server(string? client) => ParseTime(client) is { } t ? Iso(t + skew > now ? now : t + skew) : null;

        string machineId = req.MachineId!;
        var done = new List<string>();
        using var c = Open();
        Exec(c, "BEGIN IMMEDIATE");
        string version = Cut(req.AppVersion, 40), user = Cut(req.UserName, 100);
        using (var cmd = Cmd(c, @"UPDATE devices SET machine_name = @mn, user_name = @un, app_version = @av, os = @os, last_ip = @ip, last_seen = @now,
                allow_capture = @ac, verify_mode = @vm, database = @db WHERE machine_id = @m",
            ("@mn", Cut(req.MachineName, 100)), ("@un", user), ("@av", version), ("@os", Cut(req.Os, 100)), ("@ip", ip), ("@now", Iso(now)),
            ("@ac", req.AllowCapture ? 1 : 0), ("@vm", req.VerifyMode ? 1 : 0), ("@db", Cut(req.Database, 200)), ("@m", machineId)))
            cmd.ExecuteNonQuery();
        if (req.Summary is { Count: > 0 and <= 50 })
        {
            using var cmd = Cmd(c, "UPDATE devices SET summary = @s, summary_at = @t WHERE machine_id = @m",
                ("@s", System.Text.Json.JsonSerializer.Serialize(req.Summary)), ("@t", Iso(now)), ("@m", machineId));
            cmd.ExecuteNonQuery();
        }

        string sid = req.SessionId!;
        string? previous;
        using (var get = Cmd(c, "SELECT last_seen FROM device_sessions WHERE id = @id AND machine_id = @m", ("@id", sid), ("@m", machineId)))
            previous = get.ExecuteScalar() as string;
        if (previous == null)
        {
            using var ins = Cmd(c, @"INSERT OR IGNORE INTO device_sessions(id, machine_id, started_at, last_seen, ip, app_version, user_name)
                VALUES(@id, @m, @s, @now, @ip, @v, @u)",
                ("@id", sid), ("@m", machineId), ("@s", Server(req.StartedAt) ?? Iso(now)), ("@now", Iso(now)), ("@ip", ip), ("@v", version), ("@u", user));
            ins.ExecuteNonQuery();
        }
        else if (req.Gaps is not { Length: > 0 } && ParseTime(previous) is { } prev && now - prev > OnlineTimeout)
        {
            SaveGap(c, sid, previous, Iso(now), "offline");
        }
        foreach (var g in (req.Gaps ?? Array.Empty<GapIn>()).Take(100))
            if (Server(g.From) is { } from && Server(g.To) is { } to) SaveGap(c, sid, from, to, g.Kind);
        using (var up = Cmd(c, "UPDATE device_sessions SET last_seen = @now, ip = @ip, ended_at = @e, end_reason = @r WHERE id = @id AND machine_id = @m",
            ("@now", Iso(now)), ("@ip", ip), ("@e", req.Closing ? Iso(now) : ""), ("@r", req.Closing ? "exit" : ""), ("@id", sid), ("@m", machineId)))
            up.ExecuteNonQuery();

        foreach (var h in (req.History ?? Array.Empty<SessionIn>()).Take(200))
        {
            if (h.SessionId == null) continue;
            done.Add(h.SessionId);
            if (!IsGuid(h.SessionId) || h.SessionId == sid) continue;
            if (Server(h.StartedAt) is not { } s || Server(h.EndedAt) is not { } e) continue;
            string reason = h.Reason == "exit" ? "exit" : "crash";
            using (var ins = Cmd(c, @"INSERT INTO device_sessions(id, machine_id, started_at, last_seen, ended_at, end_reason, app_version, user_name)
                VALUES(@id, @m, @s, @e, @e, @r, @v, @u)
                ON CONFLICT(id) DO UPDATE SET last_seen = excluded.last_seen, ended_at = excluded.ended_at, end_reason = excluded.end_reason
                WHERE device_sessions.machine_id = excluded.machine_id",
                ("@id", h.SessionId), ("@m", machineId), ("@s", s), ("@e", e), ("@r", reason), ("@v", Cut(h.AppVersion, 40)), ("@u", user)))
                ins.ExecuteNonQuery();
            foreach (var g in (h.Gaps ?? Array.Empty<GapIn>()).Take(100))
                if (Server(g.From) is { } from && Server(g.To) is { } to) SaveGap(c, h.SessionId, from, to, g.Kind);
        }
        Exec(c, "COMMIT");

        if (DateTime.UtcNow - _lastPresencePurge > TimeSpan.FromHours(1))
        {
            _lastPresencePurge = DateTime.UtcNow;
            PurgePresence(c, GetPresenceSettings(c).RetentionDays);
        }
        return done;
    }

    private static void SaveGap(SqliteConnection c, string sessionId, string from, string to, string? kind)
    {
        if (string.CompareOrdinal(to, from) <= 0) return;
        using var cmd = Cmd(c, "INSERT OR REPLACE INTO session_gaps(session_id, from_at, to_at, kind) VALUES(@s, @f, @t, @k)",
            ("@s", sessionId), ("@f", from), ("@t", to), ("@k", kind == "sleep" ? "sleep" : "offline"));
        cmd.ExecuteNonQuery();
    }

    private static void PurgePresence(SqliteConnection c, int days)
    {
        using (var cmd = Cmd(c, "DELETE FROM device_sessions WHERE last_seen < @b", ("@b", Iso(DateTimeOffset.UtcNow.AddDays(-days)))))
            cmd.ExecuteNonQuery();
        Exec(c, "DELETE FROM session_gaps WHERE session_id NOT IN (SELECT id FROM device_sessions)");
    }

    /// <summary>
    /// 最后心跳不早于这个时间、且没有退出的会话算在线。
    /// 服务器刚启动时还没收到新的心跳，以停机前收到的最后一次心跳为准，避免全部误判为离线。
    /// </summary>
    private static string OnlineSince(SqliteConnection c)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - StartedAt < OnlineTimeout)
        {
            using var cmd = Cmd(c, "SELECT MAX(last_seen) FROM device_sessions WHERE last_seen < @s", ("@s", Iso(StartedAt)));
            if (ParseTime(cmd.ExecuteScalar() as string) is { } last) return Iso(last - OnlineTimeout);
        }
        return Iso(now - OnlineTimeout);
    }

    public Dictionary<string, Presence> GetPresence()
    {
        using var c = Open();
        string since = OnlineSince(c);
        var map = new Dictionary<string, Presence>();
        using var cmd = Cmd(c, @"
SELECT d.machine_id, d.allow_capture, d.verify_mode, d.database, d.is_test,
  EXISTS(SELECT 1 FROM device_sessions s WHERE s.machine_id = d.machine_id AND s.ended_at = '' AND s.last_seen >= @since),
  (SELECT CASE WHEN s.ended_at = '' THEN 'lost' ELSE s.end_reason END FROM device_sessions s WHERE s.machine_id = d.machine_id ORDER BY s.last_seen DESC LIMIT 1),
  d.database <> ''
FROM devices d", ("@since", since));
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            bool online = r.GetInt64(5) != 0;
            string reason = r.IsDBNull(6) ? "" : r.GetString(6);
            map[r.GetString(0)] = new Presence(online, reason.Length > 0 || r.GetInt64(7) != 0, online ? "" : reason,
                r.GetInt64(1) != 0, r.GetInt64(2) != 0, r.GetString(3), r.GetInt64(4) != 0);
        }
        return map;
    }

    public List<SessionRow> GetSessions(string machineId, int limit = 1000)
    {
        using var c = Open();
        string since = OnlineSince(c);
        var gaps = new Dictionary<string, List<SessionGap>>();
        using (var cmd = Cmd(c, @"SELECT g.session_id, g.from_at, g.to_at, g.kind FROM session_gaps g
                JOIN device_sessions s ON s.id = g.session_id WHERE s.machine_id = @m ORDER BY g.from_at", ("@m", machineId)))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                if (!gaps.TryGetValue(r.GetString(0), out var l)) gaps[r.GetString(0)] = l = new();
                l.Add(new SessionGap(r.GetString(1), r.GetString(2), r.GetString(3)));
            }
        var list = new List<SessionRow>();
        using (var cmd = Cmd(c, @"SELECT id, started_at, last_seen, ended_at, end_reason, ip, app_version, user_name FROM device_sessions
                WHERE machine_id = @m ORDER BY started_at DESC LIMIT @n", ("@m", machineId), ("@n", limit)))
        using (var r = cmd.ExecuteReader())
            while (r.Read())
            {
                string last = r.GetString(2), ended = r.GetString(3);
                string state = ended.Length > 0 ? r.GetString(4) : string.CompareOrdinal(last, since) >= 0 ? "online" : "lost";
                list.Add(new SessionRow(r.GetString(0), r.GetString(1), ended.Length > 0 ? ended : last, state,
                    r.GetString(5), r.GetString(6), r.GetString(7), gaps.GetValueOrDefault(r.GetString(0)) ?? new()));
            }
        return list;
    }

    /// <summary>自动上报的汇总数字（JSON 文本，没有则为空）和时间。</summary>
    public (string Json, string At) GetSummary(string machineId)
    {
        using var c = Open();
        using var cmd = Cmd(c, "SELECT summary, summary_at FROM devices WHERE machine_id = @m", ("@m", machineId));
        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.GetString(0), r.GetString(1)) : ("", "");
    }

    public Device? GetDevice(long id) => FindDevice("d.id = @v", id);
    public Device? GetDevice(string machineId) => FindDevice("d.machine_id = @v", machineId);

    private Device? FindDevice(string where, object value)
    {
        using var c = Open();
        using var cmd = Cmd(c, DeviceSelect + " WHERE " + where, ("@v", value));
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadDevice(r) : null;
    }

    public string? SetTestDevice(long id, bool isTest)
    {
        var d = GetDevice(id);
        if (d == null) return "设备不存在";
        using var c = Open();
        using (var cmd = Cmd(c, "UPDATE devices SET is_test = @t WHERE id = @id AND is_test <> @t", ("@t", isTest ? 1 : 0), ("@id", id)))
            if (cmd.ExecuteNonQuery() > 0) AddEvent(c, d.MachineId, "device", isTest ? "设为测试设备" : "取消测试设备");
        return null;
    }

    public void Log(string machineId, string action, string detail)
    {
        using var c = Open();
        AddEvent(c, machineId, action, detail);
    }

    // ───────── 设置 ─────────

    public PresenceSettings GetPresenceSettings()
    {
        using var c = Open();
        return GetPresenceSettings(c);
    }

    private static PresenceSettings GetPresenceSettings(SqliteConnection c)
    {
        int Get(string key, int fallback)
        {
            using var cmd = Cmd(c, "SELECT value FROM settings WHERE key = @k", ("@k", key));
            return int.TryParse(cmd.ExecuteScalar() as string, out int v) ? v : fallback;
        }
        return new PresenceSettings(Math.Clamp(Get("presence_retention_days", 90), 1, 3650),
            Math.Clamp(Get("snapshot_keep", 5), 1, 100), Math.Clamp(Get("snapshot_days", 30), 1, 3650));
    }

    public string? SavePresenceSettings(PresenceSettings s)
    {
        if (s.RetentionDays is < 1 or > 3650) return "在线记录保存天数应在 1〜3650 之间";
        if (s.SnapshotKeep is < 1 or > 100) return "每台设备保留的快照数应在 1〜100 之间";
        if (s.SnapshotDays is < 1 or > 3650) return "快照保存天数应在 1〜3650 之间";
        using var c = Open();
        SetSetting(c, "presence_retention_days", s.RetentionDays.ToString());
        SetSetting(c, "snapshot_keep", s.SnapshotKeep.ToString());
        SetSetting(c, "snapshot_days", s.SnapshotDays.ToString());
        AddEvent(c, "", "settings", $"在线记录保存天数={s.RetentionDays} 快照份数={s.SnapshotKeep} 快照天数={s.SnapshotDays}");
        PurgePresence(c, s.RetentionDays);
        return null;
    }
}
