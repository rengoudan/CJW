using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace JwLicenseServer;

/// <summary>客户端上报的一条异常（POST /api/errors 的 reports[]）。</summary>
public sealed record ErrorReportIn(string? Id, string? Time, string? Level, string? Type, string? Message, string? Context,
    string? Stack, int? Count, string? AppVersion);

/// <summary>POST /api/errors 的请求体。</summary>
public sealed record ErrorBatch(string? MachineId, string? MachineName, string? UserName, string? Os, ErrorReportIn[]? Reports);

/// <summary>同一类异常（signature 相同）的汇总。</summary>
public sealed record ErrorGroup(string Signature, string ExceptionType, string Message, string Context, long Occurrences, long Reports,
    long Devices, string FirstSeen, string LastSeen, string Versions, bool Resolved, string ResolvedAt);

public sealed record ErrorReport(long RowId, string Id, string MachineId, string MachineName, string UserName, string AppVersion, string Os,
    string Ip, string Level, string ExceptionType, string Message, string Context, string StackTrace, long RepeatCount,
    string OccurredAt, string ReceivedAt, string DeviceNote, bool Registered);

/// <summary>
/// 2026年12月13日 客户端异常（error_reports 表）。
/// 同一类异常按 signature（异常类型 + 堆栈前几帧，不含 Message）归类；归类的「已处理」状态在 error_groups 表，
/// 已处理的类别再次发生时自动变回未处理。
/// </summary>
public sealed partial class Db
{
    public const int MaxStackChars = 32 * 1024;
    public const int DefaultErrorRetentionDays = 90;
    private static readonly Regex ErrorIdPattern = new("^[0-9a-fA-F]{32}$", RegexOptions.Compiled);
    private static readonly Regex StackFrame = new(@"^\s*at\s+(.+?)(\s+in\s+.+)?$", RegexOptions.Compiled | RegexOptions.Multiline);
    private DateTime _lastErrorPurge = DateTime.MinValue;

    private static void InitErrors(SqliteConnection c)
    {
        Exec(c, @"
CREATE TABLE IF NOT EXISTS error_reports(
  row_id INTEGER PRIMARY KEY AUTOINCREMENT,
  id TEXT NOT NULL UNIQUE,
  machine_id TEXT NOT NULL,
  machine_name TEXT NOT NULL DEFAULT '',
  user_name TEXT NOT NULL DEFAULT '',
  app_version TEXT NOT NULL DEFAULT '',
  os TEXT NOT NULL DEFAULT '',
  ip TEXT NOT NULL DEFAULT '',
  level TEXT NOT NULL DEFAULT '',
  exception_type TEXT NOT NULL DEFAULT '',
  message TEXT NOT NULL DEFAULT '',
  context TEXT NOT NULL DEFAULT '',
  stack_trace TEXT NOT NULL DEFAULT '',
  signature TEXT NOT NULL,
  repeat_count INTEGER NOT NULL DEFAULT 1,
  occurred_at TEXT NOT NULL,
  received_at TEXT NOT NULL);
CREATE INDEX IF NOT EXISTS ix_error_reports_signature ON error_reports(signature);
CREATE INDEX IF NOT EXISTS ix_error_reports_received ON error_reports(received_at);
CREATE TABLE IF NOT EXISTS error_groups(
  signature TEXT PRIMARY KEY,
  resolved INTEGER NOT NULL DEFAULT 0,
  resolved_at TEXT NOT NULL DEFAULT '');");
    }

    /// <summary>归类用的特征：异常类型 + 堆栈里最内层异常的前 5 帧（去掉文件名・行号，避免不同版本编译后对不上）。</summary>
    public static string ErrorSignature(string type, string stack)
    {
        var frames = StackFrame.Matches(stack).Select(m => m.Groups[1].Value.Trim()).Take(5);
        string key = type + "\n" + string.Join("\n", frames);
        return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)))[..16].ToLowerInvariant();
    }

    /// <summary>保存一批上报。返回客户端可以删除的 id（新保存的、以前已保存过的、内容无效无法保存的）。</summary>
    public List<string> SaveErrorReports(ErrorBatch batch, string ip)
    {
        var done = new List<string>();
        string machineId = batch.MachineId!;
        string now = Now();
        using var c = Open();
        Exec(c, "BEGIN IMMEDIATE");
        foreach (var r in batch.Reports ?? Array.Empty<ErrorReportIn>())
        {
            if (r?.Id == null) continue;
            done.Add(r.Id);
            if (!ErrorIdPattern.IsMatch(r.Id)) continue; // 无效：让客户端丢掉，不再重发

            string type = Cut(r.Type, 300);
            string stack = Cut(r.Stack, MaxStackChars);
            string signature = ErrorSignature(type, stack);
            string occurred = DateTimeOffset.TryParse(r.Time, out var t) ? t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") : now;
            using (var cmd = Cmd(c, @"INSERT OR IGNORE INTO error_reports(id, machine_id, machine_name, user_name, app_version, os, ip, level,
                    exception_type, message, context, stack_trace, signature, repeat_count, occurred_at, received_at)
                VALUES(@id, @m, @mn, @un, @v, @os, @ip, @lv, @t, @msg, @ctx, @st, @sig, @cnt, @oc, @rc)",
                ("@id", r.Id.ToLowerInvariant()), ("@m", machineId), ("@mn", Cut(batch.MachineName, 100)), ("@un", Cut(batch.UserName, 100)),
                ("@v", Cut(r.AppVersion, 40)), ("@os", Cut(batch.Os, 200)), ("@ip", ip), ("@lv", Cut(r.Level, 20)), ("@t", type),
                ("@msg", Cut(r.Message, 4000)), ("@ctx", Cut(r.Context, 2000)), ("@st", stack), ("@sig", signature),
                ("@cnt", Math.Clamp(r.Count ?? 1, 1, 1_000_000)), ("@oc", occurred), ("@rc", now)))
            {
                if (cmd.ExecuteNonQuery() == 0) continue; // 以前收过（客户端没收到应答而重发）
            }
            // 已处理的类别再次发生 → 变回未处理
            using (var reopen = Cmd(c, "UPDATE error_groups SET resolved = 0 WHERE signature = @s AND resolved = 1", ("@s", signature)))
                reopen.ExecuteNonQuery();
        }
        Exec(c, "COMMIT");

        if (DateTime.UtcNow - _lastErrorPurge > TimeSpan.FromHours(1))
        {
            _lastErrorPurge = DateTime.UtcNow;
            PurgeErrors(c, GetErrorRetentionDays(c));
        }
        return done;
    }

    private static string Cut(string? s, int max)
    {
        s ??= "";
        return s.Length <= max ? s : s[..max];
    }

    private static void PurgeErrors(SqliteConnection c, int days)
    {
        string before = DateTimeOffset.UtcNow.AddDays(-days).ToString("yyyy-MM-ddTHH:mm:ssZ");
        using (var cmd = Cmd(c, "DELETE FROM error_reports WHERE received_at < @b", ("@b", before)))
            cmd.ExecuteNonQuery();
        Exec(c, "DELETE FROM error_groups WHERE signature NOT IN (SELECT DISTINCT signature FROM error_reports)");
    }

    public int GetErrorRetentionDays()
    {
        using var c = Open();
        return GetErrorRetentionDays(c);
    }

    private static int GetErrorRetentionDays(SqliteConnection c)
    {
        using var cmd = Cmd(c, "SELECT value FROM settings WHERE key = 'error_retention_days'");
        return int.TryParse(cmd.ExecuteScalar() as string, out int d) ? Math.Clamp(d, 1, 3650) : DefaultErrorRetentionDays;
    }

    public string? SetErrorRetentionDays(int days)
    {
        if (days is < 1 or > 3650) return "保存天数应在 1〜3650 之间";
        using var c = Open();
        SetSetting(c, "error_retention_days", days.ToString());
        AddEvent(c, "", "errors", $"异常保存天数={days}");
        PurgeErrors(c, days);
        return null;
    }

    /// <param name="status">open = 未处理（默认）、resolved = 已处理、all。</param>
    public List<ErrorGroup> GetErrorGroups(string? status, string? version, string? machineId, string? q, int days)
    {
        var where = new List<string>();
        var args = new List<(string, object?)>();
        if (days > 0)
        {
            where.Add("e.occurred_at >= @since");
            args.Add(("@since", DateTimeOffset.UtcNow.AddDays(-days).ToString("yyyy-MM-ddTHH:mm:ssZ")));
        }
        if (!string.IsNullOrWhiteSpace(version)) { where.Add("e.app_version = @v"); args.Add(("@v", version.Trim())); }
        if (!string.IsNullOrWhiteSpace(machineId)) { where.Add("e.machine_id = @m"); args.Add(("@m", machineId.Trim().ToUpperInvariant())); }
        if (!string.IsNullOrWhiteSpace(q))
        {
            where.Add("(e.exception_type LIKE @q OR e.message LIKE @q OR e.context LIKE @q OR e.stack_trace LIKE @q OR e.machine_name LIKE @q)");
            args.Add(("@q", "%" + q.Trim() + "%"));
        }
        string having = status switch
        {
            "resolved" => "HAVING COALESCE(MAX(g.resolved), 0) = 1",
            "all" => "",
            _ => "HAVING COALESCE(MAX(g.resolved), 0) = 0",
        };
        // 类别的代表内容取最新一条
        string sql = $@"
SELECT e.signature,
       (SELECT x.exception_type FROM error_reports x WHERE x.signature = e.signature ORDER BY x.occurred_at DESC LIMIT 1),
       (SELECT x.message FROM error_reports x WHERE x.signature = e.signature ORDER BY x.occurred_at DESC LIMIT 1),
       (SELECT x.context FROM error_reports x WHERE x.signature = e.signature ORDER BY x.occurred_at DESC LIMIT 1),
       SUM(e.repeat_count), COUNT(*), COUNT(DISTINCT e.machine_id), MIN(e.occurred_at), MAX(e.occurred_at),
       GROUP_CONCAT(DISTINCT e.app_version), COALESCE(MAX(g.resolved), 0), COALESCE(MAX(g.resolved_at), '')
FROM error_reports e LEFT JOIN error_groups g ON g.signature = e.signature
{(where.Count > 0 ? "WHERE " + string.Join(" AND ", where) : "")}
GROUP BY e.signature {having}
ORDER BY MAX(e.occurred_at) DESC
LIMIT 500";
        using var c = Open();
        using var cmd = Cmd(c, sql, args.ToArray());
        using var r = cmd.ExecuteReader();
        var list = new List<ErrorGroup>();
        while (r.Read())
        {
            string versions = string.Join(", ", (r.IsDBNull(9) ? "" : r.GetString(9))
                .Split(',', StringSplitOptions.RemoveEmptyEntries).OrderByDescending(v => v, StringComparer.Ordinal));
            list.Add(new ErrorGroup(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4), r.GetInt64(5),
                r.GetInt64(6), r.GetString(7), r.GetString(8), versions, r.GetInt64(10) == 1, r.GetString(11)));
        }
        return list;
    }

    public List<ErrorReport> GetErrorReports(string signature, int limit)
    {
        using var c = Open();
        using var cmd = Cmd(c, @"
SELECT e.row_id, e.id, e.machine_id, e.machine_name, e.user_name, e.app_version, e.os, e.ip, e.level, e.exception_type, e.message,
       e.context, e.stack_trace, e.repeat_count, e.occurred_at, e.received_at, COALESCE(d.note, ''), d.id IS NOT NULL
FROM error_reports e LEFT JOIN devices d ON d.machine_id = e.machine_id
WHERE e.signature = @s ORDER BY e.occurred_at DESC LIMIT @n", ("@s", signature), ("@n", Math.Clamp(limit, 1, 1000)));
        using var r = cmd.ExecuteReader();
        var list = new List<ErrorReport>();
        while (r.Read())
            list.Add(new ErrorReport(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5),
                r.GetString(6), r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12),
                r.GetInt64(13), r.GetString(14), r.GetString(15), r.GetString(16), r.GetInt64(17) == 1));
        return list;
    }

    public string? SetErrorGroupResolved(string signature, bool resolved)
    {
        using var c = Open();
        using (var check = Cmd(c, "SELECT COUNT(*) FROM error_reports WHERE signature = @s", ("@s", signature)))
            if ((long)check.ExecuteScalar()! == 0) return "该类异常不存在";
        using var cmd = Cmd(c, @"INSERT INTO error_groups(signature, resolved, resolved_at) VALUES(@s, @r, @t)
            ON CONFLICT(signature) DO UPDATE SET resolved = excluded.resolved, resolved_at = excluded.resolved_at",
            ("@s", signature), ("@r", resolved ? 1 : 0), ("@t", resolved ? Now() : ""));
        cmd.ExecuteNonQuery();
        AddEvent(c, "", "errors", $"{(resolved ? "标记已处理" : "改回未处理")} {signature}");
        return null;
    }

    public string? DeleteErrorGroup(string signature)
    {
        using var c = Open();
        using var cmd = Cmd(c, "DELETE FROM error_reports WHERE signature = @s", ("@s", signature));
        int n = cmd.ExecuteNonQuery();
        if (n == 0) return "该类异常不存在";
        using (var g = Cmd(c, "DELETE FROM error_groups WHERE signature = @s", ("@s", signature))) g.ExecuteNonQuery();
        AddEvent(c, "", "errors", $"删除 {signature}（{n} 条）");
        return null;
    }
}
