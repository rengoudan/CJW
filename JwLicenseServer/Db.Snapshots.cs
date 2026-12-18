using Microsoft.Data.Sqlite;

namespace JwLicenseServer;

/// <param name="Status">requested（等设备来取）/ uploading / ready / failed / cancelled。</param>
public sealed record Snapshot(string Id, string MachineId, string Status, bool IncludeDrawings, string RequestedAt, string CompletedAt,
    string CapturedAt, long Size, long Received, string Sha256, string AppVersion, string Database, string Error);

/// <param name="Status">pending / downloading / imported / declined / failed / cancelled / expired。</param>
public sealed record Push(string Id, string SnapshotId, string SourceMachineId, string MachineId, string Status, string CreatedAt, string UpdatedAt, string Error);

/// <summary>2026年12月19日 业务数据快照（snapshots）和推送（pushes）。文件由 SnapshotStore 存放在 DataDir/snapshots/&lt;id&gt;/。</summary>
public sealed partial class Db
{
    private static readonly TimeSpan PushLifetime = TimeSpan.FromHours(24);

    private static void InitSnapshots(SqliteConnection c) => Exec(c, @"
CREATE TABLE IF NOT EXISTS snapshots(
  id TEXT PRIMARY KEY,
  machine_id TEXT NOT NULL,
  status TEXT NOT NULL,
  include_drawings INTEGER NOT NULL DEFAULT 0,
  requested_at TEXT NOT NULL,
  completed_at TEXT NOT NULL DEFAULT '',
  captured_at TEXT NOT NULL DEFAULT '',
  size INTEGER NOT NULL DEFAULT 0,
  received INTEGER NOT NULL DEFAULT 0,
  sha256 TEXT NOT NULL DEFAULT '',
  app_version TEXT NOT NULL DEFAULT '',
  database TEXT NOT NULL DEFAULT '',
  error TEXT NOT NULL DEFAULT '');
CREATE INDEX IF NOT EXISTS ix_snapshots_machine ON snapshots(machine_id, requested_at);
CREATE TABLE IF NOT EXISTS pushes(
  id TEXT PRIMARY KEY,
  snapshot_id TEXT NOT NULL,
  source_machine_id TEXT NOT NULL,
  machine_id TEXT NOT NULL,
  status TEXT NOT NULL,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL,
  error TEXT NOT NULL DEFAULT '');
CREATE INDEX IF NOT EXISTS ix_pushes_machine ON pushes(machine_id, status);");

    private const string SnapshotSelect = @"SELECT id, machine_id, status, include_drawings, requested_at, completed_at, captured_at, size, received,
        sha256, app_version, database, error FROM snapshots";

    private static Snapshot ReadSnapshot(SqliteDataReader r) => new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3) != 0,
        r.GetString(4), r.GetString(5), r.GetString(6), r.GetInt64(7), r.GetInt64(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12));

    private List<Snapshot> QuerySnapshots(string tail, params (string, object?)[] args)
    {
        using var c = Open();
        using var cmd = Cmd(c, SnapshotSelect + " " + tail, args);
        using var r = cmd.ExecuteReader();
        var list = new List<Snapshot>();
        while (r.Read()) list.Add(ReadSnapshot(r));
        return list;
    }

    public Snapshot? GetSnapshot(string id) => QuerySnapshots("WHERE id = @id", ("@id", id)).FirstOrDefault();
    public List<Snapshot> GetSnapshots(string machineId) => QuerySnapshots("WHERE machine_id = @m ORDER BY requested_at DESC, rowid DESC", ("@m", machineId));
    public List<Snapshot> GetAllSnapshots() => QuerySnapshots("ORDER BY requested_at DESC, rowid DESC");

    /// <summary>设备还没完成的抓取请求（同一设备同时只有一个）。</summary>
    public Snapshot? GetActiveSnapshot(string machineId) =>
        QuerySnapshots("WHERE machine_id = @m AND status IN ('requested','uploading') ORDER BY requested_at LIMIT 1", ("@m", machineId)).FirstOrDefault();

    public (string? Id, string? Error) RequestSnapshot(string machineId, bool includeDrawings)
    {
        if (GetActiveSnapshot(machineId) != null) return (null, "已有一个抓取请求在等待设备响应");
        string id = Guid.NewGuid().ToString("N");
        using var c = Open();
        using (var cmd = Cmd(c, "INSERT INTO snapshots(id, machine_id, status, include_drawings, requested_at) VALUES(@id, @m, 'requested', @d, @t)",
            ("@id", id), ("@m", machineId), ("@d", includeDrawings ? 1 : 0), ("@t", Now())))
            cmd.ExecuteNonQuery();
        AddEvent(c, machineId, "snapshot", "请求抓取业务数据" + (includeDrawings ? "（含原始图纸）" : ""));
        return (id, null);
    }

    public void SetSnapshotProgress(string id, long size, long received, string sha256)
    {
        using var c = Open();
        using var cmd = Cmd(c, "UPDATE snapshots SET status = 'uploading', size = @s, received = @r, sha256 = @h WHERE id = @id AND status IN ('requested','uploading')",
            ("@s", size), ("@r", received), ("@h", sha256), ("@id", id));
        cmd.ExecuteNonQuery();
    }

    /// <returns>false = 上传期间被取消了。</returns>
    public bool CompleteSnapshot(string id, string capturedAt, string appVersion, string database)
    {
        using var c = Open();
        using var cmd = Cmd(c, @"UPDATE snapshots SET status = 'ready', completed_at = @t, captured_at = @ca, app_version = @v, database = @d, error = ''
            WHERE id = @id AND status = 'uploading'",
            ("@t", Now()), ("@ca", Cut(capturedAt, 40)), ("@v", Cut(appVersion, 40)), ("@d", Cut(database, 200)), ("@id", id));
        if (cmd.ExecuteNonQuery() == 0) return false;
        using var m = Cmd(c, "SELECT machine_id FROM snapshots WHERE id = @id", ("@id", id));
        AddEvent(c, (string)m.ExecuteScalar()!, "snapshot", "业务数据已抓取 " + id[..8]);
        return true;
    }

    /// <summary>结束一个未完成的抓取（failed / cancelled）。</summary>
    public string? EndSnapshot(string id, string status, string error)
    {
        using var c = Open();
        using var cmd = Cmd(c, "UPDATE snapshots SET status = @s, error = @e, completed_at = @t WHERE id = @id AND status IN ('requested','uploading')",
            ("@s", status), ("@e", Cut(error, 500)), ("@t", Now()), ("@id", id));
        return cmd.ExecuteNonQuery() == 0 ? "该抓取已经结束" : null;
    }

    public void DeleteSnapshotRow(Snapshot s, string reason)
    {
        using var c = Open();
        using (var cmd = Cmd(c, "UPDATE pushes SET status = 'cancelled', updated_at = @t, error = '快照已删除' WHERE snapshot_id = @id AND status IN ('pending','downloading')",
            ("@t", Now()), ("@id", s.Id)))
            cmd.ExecuteNonQuery();
        using (var cmd = Cmd(c, "DELETE FROM snapshots WHERE id = @id", ("@id", s.Id)))
            cmd.ExecuteNonQuery();
        if (s.Status == "ready") AddEvent(c, s.MachineId, "snapshot", $"删除快照 {s.Id[..8]}（{reason}）");
    }

    // ───────── 推送 ─────────

    private const string PushSelect = "SELECT id, snapshot_id, source_machine_id, machine_id, status, created_at, updated_at, error FROM pushes";

    private static List<Push> QueryPushes(SqliteConnection c, string tail, params (string, object?)[] args)
    {
        // 超过 24 小时没完成的推送自动失效
        using (var expire = Cmd(c, "UPDATE pushes SET status = 'expired', updated_at = @t WHERE status IN ('pending','downloading') AND created_at < @b",
            ("@t", Now()), ("@b", Iso(DateTimeOffset.UtcNow - PushLifetime))))
            expire.ExecuteNonQuery();
        using var cmd = Cmd(c, PushSelect + " " + tail, args);
        using var r = cmd.ExecuteReader();
        var list = new List<Push>();
        while (r.Read())
            list.Add(new Push(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7)));
        return list;
    }

    public Push? GetPush(string id)
    {
        using var c = Open();
        return QueryPushes(c, "WHERE id = @id", ("@id", id)).FirstOrDefault();
    }

    public List<Push> GetPushes(string machineId)
    {
        using var c = Open();
        return QueryPushes(c, "WHERE machine_id = @m OR source_machine_id = @m ORDER BY created_at DESC, rowid DESC LIMIT 100", ("@m", machineId));
    }

    public Push? GetActivePush(string machineId)
    {
        using var c = Open();
        return QueryPushes(c, "WHERE machine_id = @m AND status IN ('pending','downloading') ORDER BY created_at LIMIT 1", ("@m", machineId)).FirstOrDefault();
    }

    public string? CreatePush(Snapshot snapshot, Device target)
    {
        if (snapshot.Status != "ready") return "快照还没有抓取完成";
        using var c = Open();
        using (var test = Cmd(c, "SELECT is_test FROM devices WHERE id = @id", ("@id", target.Id)))
            if (test.ExecuteScalar() is not long t || t == 0) return "只能推送到标记为「测试设备」的机器";
        if (QueryPushes(c, "WHERE machine_id = @m AND status IN ('pending','downloading')", ("@m", target.MachineId)).Count > 0)
            return "该设备还有未完成的推送，请先取消";
        using (var cmd = Cmd(c, @"INSERT INTO pushes(id, snapshot_id, source_machine_id, machine_id, status, created_at, updated_at)
            VALUES(@id, @s, @sm, @m, 'pending', @t, @t)",
            ("@id", Guid.NewGuid().ToString("N")), ("@s", snapshot.Id), ("@sm", snapshot.MachineId), ("@m", target.MachineId), ("@t", Now())))
            cmd.ExecuteNonQuery();
        AddEvent(c, snapshot.MachineId, "push", $"快照 {snapshot.Id[..8]} 推送到 {target.MachineId}（{target.MachineName}）");
        return null;
    }

    public string? SetPushStatus(string id, string status, string error)
    {
        using var c = Open();
        var p = QueryPushes(c, "WHERE id = @id", ("@id", id)).FirstOrDefault();
        if (p == null) return "推送不存在";
        if (p.Status is not ("pending" or "downloading")) return "该推送已经结束";
        using (var cmd = Cmd(c, "UPDATE pushes SET status = @s, error = @e, updated_at = @t WHERE id = @id",
            ("@s", status), ("@e", Cut(error, 500)), ("@t", Now()), ("@id", id)))
            cmd.ExecuteNonQuery();
        if (status != "downloading")
            AddEvent(c, p.MachineId, "push", $"推送 {p.SnapshotId[..8]} → {status}" + (error.Length > 0 ? "：" + Cut(error, 200) : ""));
        return null;
    }
}
