using System.Text.RegularExpressions;

namespace JwLicenseServer;

public sealed record CaptureRequest(bool IncludeDrawings);
public sealed record PushRequest(long DeviceId);
public sealed record TestFlag(bool IsTest);
public sealed record ClientStatus(string? MachineId, string? Status, string? Error);

/// <summary>2026年12月19日 在线记录・业务数据快照・推送 的接口。服务器连不到客户端，抓取和推送都在心跳的应答里告诉客户端。</summary>
public static class DeviceData
{
    private const string MachineHeader = "X-Machine-Id";

    public static void MapClient(WebApplication app, Db db, SnapshotStore store, Regex machineIdPattern, Func<HttpContext, string> clientIp)
    {
        app.MapPost("/api/heartbeat", (HeartbeatRequest req, HttpContext http) =>
        {
            if (req.MachineId == null || !machineIdPattern.IsMatch(req.MachineId) || !Db.IsGuid(req.SessionId))
                return Results.BadRequest(new { error = "invalid request" });
            string ip = clientIp(http);
            // 启动时断网・记录被删除的设备：先按普通的 checkin 登记
            if (db.GetDevice(req.MachineId) == null)
                db.Checkin(req.MachineId, Cut(req.MachineName, 100), Cut(req.UserName, 100), Cut(req.AppVersion, 40), Cut(req.Os, 100), ip);
            var accepted = db.SaveHeartbeat(req, ip);
            if (req.Closing) return Results.Ok(new { accepted });

            var capture = req.VerifyMode ? null : db.GetActiveSnapshot(req.MachineId);
            var push = db.GetActivePush(req.MachineId);
            object? pushInfo = null;
            if (push != null && db.GetSnapshot(push.SnapshotId) is { Status: "ready" } snap && db.GetDevice(snap.MachineId) is { } source)
                pushInfo = new
                {
                    push.Id, snap.Size, snap.Sha256, snap.CapturedAt,
                    sourceMachineId = source.MachineId,
                    sourceName = source.Note.Length > 0 ? source.Note : source.MachineName,
                };
            return Results.Ok(new
            {
                accepted,
                intervalSeconds = Db.HeartbeatSeconds,
                capture = capture == null ? null : new { capture.Id, capture.IncludeDrawings },
                push = pushInfo,
            });
        }).RequireRateLimiting("devices");

        // 只接收后台请求过、且属于这台设备的快照。分块上传，断了从已收到的长度继续
        app.MapPost("/api/snapshots/{id}/data", async (string id, long offset, long total, string sha256, HttpContext http) =>
        {
            var s = Db.IsGuid(id) ? db.GetSnapshot(id) : null;
            if (s == null || s.MachineId != http.Request.Headers[MachineHeader].ToString() || s.Status is not ("requested" or "uploading"))
                return Results.NotFound();
            if (!Regex.IsMatch(sha256, "^[0-9A-Fa-f]{64}$")) return Results.BadRequest(new { error = "invalid sha256" });
            var (received, done, error) = await store.AppendAsync(s, offset, total, sha256, http.Request.Body, http.RequestAborted);
            return error != null ? Results.BadRequest(new { error }) : Results.Ok(new { received, done });
        }).RequireRateLimiting("devices");

        app.MapPost("/api/snapshots/{id}/fail", (string id, ClientStatus req) =>
        {
            var s = Db.IsGuid(id) ? db.GetSnapshot(id) : null;
            if (s == null || s.MachineId != req.MachineId) return Results.NotFound();
            if (db.EndSnapshot(id, "failed", Cut(req.Error, 500)) == null) store.DeleteFiles(id);
            return Results.Ok(new { ok = true });
        }).RequireRateLimiting("devices");

        app.MapGet("/api/pushes/{id}/file", (string id, HttpContext http) =>
        {
            var p = Db.IsGuid(id) ? db.GetPush(id) : null;
            if (p == null || p.MachineId != http.Request.Headers[MachineHeader].ToString() || p.Status is not ("pending" or "downloading"))
                return Results.NotFound();
            string file = store.PackageFile(p.SnapshotId);
            if (!File.Exists(file)) return Results.NotFound();
            if (p.Status == "pending") db.SetPushStatus(id, "downloading", "");
            return Results.File(file, "application/zip", enableRangeProcessing: true);
        }).RequireRateLimiting("devices");

        app.MapPost("/api/pushes/{id}/status", (string id, ClientStatus req) =>
        {
            var p = Db.IsGuid(id) ? db.GetPush(id) : null;
            if (p == null || p.MachineId != req.MachineId) return Results.NotFound();
            if (req.Status is not ("imported" or "declined" or "failed")) return Results.BadRequest(new { error = "invalid status" });
            return Reply(db.SetPushStatus(id, req.Status, Cut(req.Error, 500)));
        }).RequireRateLimiting("devices");
    }

    public static void MapAdmin(RouteGroupBuilder admin, Db db, SnapshotStore store)
    {
        // 列表用：机器码 → 在线状态等
        admin.MapGet("/presence", () => Results.Ok(db.GetPresence()));

        admin.MapGet("/devices/{id:long}/detail", (long id) =>
        {
            var d = db.GetDevice(id);
            if (d == null) return Results.BadRequest(new { error = "设备不存在" });
            var (summary, summaryAt) = db.GetSummary(d.MachineId);
            return Results.Ok(new
            {
                device = d,
                presence = db.GetPresence().GetValueOrDefault(d.MachineId),
                sessions = db.GetSessions(d.MachineId),
                summary = summary.Length == 0 ? null : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, long>>(summary),
                summaryAt,
                snapshots = db.GetSnapshots(d.MachineId),
                pushes = db.GetPushes(d.MachineId),
            });
        });

        admin.MapPut("/devices/{id:long}/test", (long id, TestFlag req) => Reply(db.SetTestDevice(id, req.IsTest)));

        admin.MapPost("/devices/{id:long}/capture", (long id, CaptureRequest req) =>
        {
            var d = db.GetDevice(id);
            if (d == null) return Reply("设备不存在");
            var p = db.GetPresence()[d.MachineId];
            if (!p.Supported) return Reply("该设备的客户端版本不支持抓取，请先更新客户端");
            if (p.VerifyMode) return Reply("该设备正处于检证模式，切回通常模式后才能抓取");
            if (!p.AllowCapture) return Reply("该设备没有允许获取数据（客户端 appconfig.json 的 Support.AllowDataCapture 为 false）");
            return Reply(db.RequestSnapshot(d.MachineId, req.IncludeDrawings).Error);
        });

        Snapshot? Ready(string id) => Db.IsGuid(id) && db.GetSnapshot(id) is { Status: "ready" } s ? s : null;
        IResult Missing() => Results.NotFound(new { error = "快照不存在" });

        admin.MapPost("/snapshots/{id}/cancel", (string id) =>
        {
            if (!Db.IsGuid(id)) return Missing();
            string? error = db.EndSnapshot(id, "cancelled", "");
            if (error == null) store.DeleteFiles(id);
            return Reply(error);
        });
        admin.MapDelete("/snapshots/{id}", (string id) =>
        {
            var s = Db.IsGuid(id) ? db.GetSnapshot(id) : null;
            if (s == null) return Missing();
            store.Delete(s, "手动删除");
            return Reply(null);
        });
        admin.MapGet("/snapshots/{id}/projects", (string id) =>
        {
            var s = Ready(id);
            if (s == null) return Missing();
            db.Log(s.MachineId, "snapshot", "查看快照 " + id[..8]);
            return Results.Ok(store.GetProjects(id));
        });
        admin.MapGet("/snapshots/{id}/floors/{floorId}", (string id, string floorId) =>
            Ready(id) == null ? Missing() : Results.Ok(store.GetFloor(id, floorId)));
        admin.MapGet("/snapshots/{id}/file", (string id) =>
        {
            var s = Ready(id);
            if (s == null) return Missing();
            db.Log(s.MachineId, "snapshot", "下载快照 " + id[..8]);
            return Results.File(store.PackageFile(id), "application/zip", $"RGBJW-{s.MachineId}-{id[..8]}.zip");
        });
        admin.MapPost("/snapshots/{id}/push", (string id, PushRequest req) =>
        {
            var s = Ready(id);
            if (s == null) return Missing();
            var target = db.GetDevice(req.DeviceId);
            return Reply(target == null ? "设备不存在" : db.CreatePush(s, target));
        });
        admin.MapPost("/pushes/{id}/cancel", (string id) => Db.IsGuid(id) ? Reply(db.SetPushStatus(id, "cancelled", "")) : Results.NotFound());

        admin.MapGet("/presence-settings", () => Results.Ok(db.GetPresenceSettings()));
        admin.MapPut("/presence-settings", (PresenceSettings req) => Reply(db.SavePresenceSettings(req)));
    }

    private static IResult Reply(string? error) => error == null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });

    private static string Cut(string? s, int max)
    {
        s = (s ?? "").Trim();
        return s.Length <= max ? s : s[..max];
    }
}
