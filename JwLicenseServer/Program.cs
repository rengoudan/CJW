using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using JwLicenseServer;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

// 2026年12月8日 RGBJW 授权服务端。
// ・POST /api/checkin   客户端上报机器码，返回签名令牌（允许／吊销／待审核 + 功能列表）。
// ・POST /api/errors    2026年12月13日 客户端异常上报（管理页面「异常」）。
// ・POST /api/heartbeat 2026年12月19日 在线记录；/api/snapshots・/api/pushes 业务数据的抓取和推送（DeviceData.cs）。
// ・/admin/             管理页面（设备・级别・设置・版本管理）。需要管理员密码。
// ・/updates/…、/download  2026年12月13日 安装包更新（Velopack 清单和文件）、最新安装程序下载。
// ・POST /api/releases/upload  打包脚本上传安装包（Authorization: Bearer <Upload:Token>）。
// 配置见 appsettings.json：DataDir（数据目录）、PathBase（部署在子路径时）、TrustProxy（在反向代理后面时）、Admin:Password、
// Upload:Token、Upload:MaxMB、SqlServer:ConnectionString（软件用户所在的业务数据库，UserStore.cs）。

// 日期・数字的格式不受服务器系统语言影响
CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

// 2026年12月13日 配置（appsettings*.json）和 wwwroot 一律从 exe 所在目录读。
// 默认是「当前目录」：从别的目录启动（快捷方式、计划任务、服务）时找不到 appsettings.Production.json，
// 会退回默认地址 http://127.0.0.1:5000。开发时（dotnet run，bin 下没有 wwwroot）仍用默认（项目目录）。
string exeDir = AppContext.BaseDirectory;
var builder = File.Exists(Path.Combine(exeDir, "wwwroot", "admin.html"))
    ? WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = exeDir })
    : WebApplication.CreateBuilder(args);
var config = builder.Configuration;

string dataDir = Path.GetFullPath(config["DataDir"] ?? "App_Data", builder.Environment.ContentRootPath);
Directory.CreateDirectory(dataDir);

var db = new Db(Path.Combine(dataDir, "license.db"));
var signer = new TokenSigner(Path.Combine(dataDir, "signing-key.pem"));
byte[] adminPasswordHash = SHA256.HashData(Encoding.UTF8.GetBytes(ResolveAdminPassword(config, dataDir, out string? passwordFile)));
var releases = new ReleaseStore(db, dataDir);
var users = new UserStore(config["SqlServer:ConnectionString"]);
string uploadToken = config["Upload:Token"] ?? "";
// 2026年12月19日 业务数据快照（客户端分块上传；Snapshot:MaxMB = 单个数据包的上限）
var snapshots = new SnapshotStore(db, dataDir, Math.Clamp(config.GetValue<long?>("Snapshot:MaxMB") ?? 1024, 1, 8192) * 1024 * 1024);
long uploadMaxBytes = Math.Clamp(config.GetValue<long?>("Upload:MaxMB") ?? 1024, 1, 8192) * 1024 * 1024;

builder.Services.AddSingleton(db);
builder.Services.AddSingleton(signer);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "jwlicense_admin";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.SlidingExpiration = true;
    // 接口不跳转登录页，直接回 401／403
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("checkin", c => RateLimitPartition.GetFixedWindowLimiter(ClientIp(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("login", c => RateLimitPartition.GetFixedWindowLimiter(ClientIp(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) }));
    o.AddPolicy("updates", c => RateLimitPartition.GetFixedWindowLimiter(ClientIp(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 120, Window = TimeSpan.FromMinutes(1) }));
    // 心跳・快照・推送。同一公司的多台设备共用一个 IP，所以放宽
    o.AddPolicy("devices", c => RateLimitPartition.GetFixedWindowLimiter(ClientIp(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 1200, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("errors", c => RateLimitPartition.GetFixedWindowLimiter(ClientIp(c),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});
if (config.GetValue<bool>("TrustProxy"))
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

var app = builder.Build();

if (config.GetValue<bool>("TrustProxy")) app.UseForwardedHeaders();
string pathBase = (config["PathBase"] ?? "").TrimEnd('/');
if (pathBase.Length > 0) app.UsePathBase(pathBase);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// 启动诊断：用的是哪个环境、读了哪些配置文件、监听在哪里（部署时最常见的问题是配置文件没被读到）
string envFile = $"appsettings.{builder.Environment.EnvironmentName}.json";
app.Logger.LogInformation("环境：{Env}　程序目录：{Root}", builder.Environment.EnvironmentName, builder.Environment.ContentRootPath);
foreach (var name in new[] { "appsettings.json", envFile })
    app.Logger.LogInformation("配置文件 {File}：{State}", name,
        File.Exists(Path.Combine(builder.Environment.ContentRootPath, name)) ? "已读取" : "不存在");
if (builder.Environment.IsProduction() && !File.Exists(Path.Combine(builder.Environment.ContentRootPath, envFile)))
    app.Logger.LogWarning("没有 {File}：证书和端口（Kestrel）、数据目录、密码、上传令牌都没有配置，" +
        "将使用默认地址。请把 appsettings.Production.example.json 复制为 {File} 并填写（注意不要变成 .json.txt）。", envFile, envFile);
string? configuredUrl = config["Kestrel:Endpoints:Https:Url"] ?? config["urls"] ?? config["ASPNETCORE_URLS"];
app.Logger.LogInformation("监听地址（配置）：{Url}", configuredUrl ?? "未配置 → 默认 http://localhost:5000");
app.Logger.LogInformation("数据目录：{DataDir}", dataDir);
app.Logger.LogInformation("客户端公钥（填入 JwLicense/LicenseDefaults.cs）：{PublicKey}", signer.PublicKey);
if (passwordFile != null)
    app.Logger.LogWarning("未配置 Admin:Password，已生成随机管理员密码，保存在：{File}", passwordFile);

// ───────── 客户端接口 ─────────

var machineIdPattern = new Regex("^[A-Z2-9]{5}(-[A-Z2-9]{5}){3}$", RegexOptions.Compiled);

app.MapPost("/api/checkin", (CheckinRequest req, HttpContext http) =>
{
    if (req.MachineId == null || !machineIdPattern.IsMatch(req.MachineId))
        return Results.BadRequest(new { error = "invalid machineId" });

    var (device, features, settings) = db.Checkin(req.MachineId, Cut(req.MachineName), Cut(req.UserName),
        Cut(req.AppVersion, 40), Cut(req.Os), ClientIp(http));

    bool allowed = device.Status == DeviceStatus.Allowed;
    string token = signer.Sign(device.MachineId, device.Status, allowed ? device.LevelName : "",
        allowed ? features : Array.Empty<string>(), DateTimeOffset.UtcNow, settings.TokenDays, settings.RefreshMinutes);
    return Results.Ok(new { token });
}).RequireRateLimiting("checkin");

// 2026年12月13日 客户端异常上报（JwLogging/ErrorOutbox → JwLicense/ErrorUploader）。
// 客户端里不放密钥（放了也能从 exe 里取出），靠机器码格式・单次大小・按 IP 限流防滥用；
// 授权检查关闭时设备不会登记，所以未登记的机器码也接收（管理页面里标为「未登记」）。
// 返回 accepted = 客户端可以删除的 id（新保存的・以前收过的・无效的）。
app.MapPost("/api/errors", async (HttpContext http) =>
{
    if (http.Request.ContentLength is > 512 * 1024) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    ErrorBatch? batch;
    try { batch = await http.Request.ReadFromJsonAsync<ErrorBatch>(http.RequestAborted); }
    catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or BadHttpRequestException)
    {
        return Results.BadRequest(new { error = "invalid json" });
    }
    if (batch?.MachineId == null || !machineIdPattern.IsMatch(batch.MachineId) || batch.Reports == null)
        return Results.BadRequest(new { error = "invalid machineId" });
    if (batch.Reports.Length > 50) return Results.BadRequest(new { error = "too many reports" });
    var accepted = db.SaveErrorReports(batch, ClientIp(http));
    return Results.Ok(new { accepted });
}).RequireRateLimiting("errors");

DeviceData.MapClient(app, db, snapshots, machineIdPattern, ClientIp);

// ───────── 管理：登录 ─────────

// 根地址给客户看下载页面；管理页面在 /admin/
app.MapGet("/", () => Results.Redirect("downloads/"));
// 页面里的地址都是相对路径（api/…、login），所以必须以 /admin/ 结尾打开
app.MapGet("/admin", (HttpContext http, IWebHostEnvironment env) =>
    http.Request.Path.Value!.EndsWith('/')
        ? Results.File(Path.Combine(env.ContentRootPath, "wwwroot", "admin.html"), "text/html; charset=utf-8")
        : Results.Redirect(http.Request.PathBase + "/admin/"));

app.MapPost("/admin/login", async (LoginRequest req, HttpContext http) =>
{
    byte[] given = SHA256.HashData(Encoding.UTF8.GetBytes(req.Password ?? ""));
    if (!CryptographicOperations.FixedTimeEquals(given, adminPasswordHash))
    {
        app.Logger.LogWarning("管理员登录失败 {Ip}", ClientIp(http));
        return Results.Json(new { error = "密码不正确" }, statusCode: StatusCodes.Status401Unauthorized);
    }
    var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "admin") }, CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(new ClaimsPrincipal(identity));
    return Results.Ok(new { ok = true });
}).RequireRateLimiting("login");

app.MapPost("/admin/logout", async (HttpContext http) =>
{
    await http.SignOutAsync();
    return Results.Ok(new { ok = true });
});

// ───────── 管理：数据 ─────────

var admin = app.MapGroup("/admin/api").RequireAuthorization();

admin.MapGet("/info", () => Results.Ok(new
{
    publicKey = signer.PublicKey,
    features = Features.All.Select(f => new { id = f.Id, name = f.Name }),
}));

admin.MapGet("/devices", (string? q, string? status) => Results.Ok(db.GetDevices(q, status)));
admin.MapPut("/devices/{id:long}", (long id, DeviceUpdate req) => Reply(db.UpdateDevice(id, req.Status, req.LevelId, req.Note, req.UpdateChannel)));
admin.MapDelete("/devices/{id:long}", (long id) =>
{
    if (db.GetDevice(id) is { } d) snapshots.DeleteDevice(d.MachineId);
    return Reply(db.DeleteDevice(id));
});
DeviceData.MapAdmin(admin, db, snapshots);

admin.MapGet("/levels", () => Results.Ok(db.GetLevels()));
admin.MapPost("/levels", (LevelUpdate req) => Reply(db.SaveLevel(null, req.Name, req.Features)));
admin.MapPut("/levels/{id:long}", (long id, LevelUpdate req) => Reply(db.SaveLevel(id, req.Name, req.Features)));
admin.MapDelete("/levels/{id:long}", (long id) => Reply(db.DeleteLevel(id)));

// 2026年12月24日 软件用户（业务用 SQL Server 的 JwUserDatas）。操作记录里不写密码
admin.MapGet("/users", () =>
{
    var (list, error) = users.List();
    return Results.Ok(new { target = users.Target, error, users = list });
});
admin.MapPost("/users", (UserCreate req) =>
    UserReply(users.Create(req.Account, req.DisplayName, req.Password), "新增用户 " + req.Account?.Trim()));
admin.MapPut("/users/{id:long}", (long id, UserUpdate req) =>
{
    var (account, error) = users.Update(id, req.DisplayName, req.IsEnabled);
    return UserReply(error, $"修改用户 {account}：姓名={req.DisplayName?.Trim()} 状态={(req.IsEnabled ? "启用" : "停用")}");
});
admin.MapPut("/users/{id:long}/password", (long id, UserPassword req) =>
{
    var (account, error) = users.ResetPassword(id, req.Password);
    return UserReply(error, "重置密码 " + account);
});
admin.MapDelete("/users/{id:long}", (long id) =>
{
    var (account, error) = users.Delete(id);
    return UserReply(error, "删除用户 " + account);
});

admin.MapGet("/settings", () => Results.Ok(db.GetSettings()));
admin.MapPut("/settings", (Settings req) => Reply(db.SaveSettings(req)));

admin.MapGet("/events", (int? limit) => Results.Ok(db.GetEvents(limit ?? 200)));

// ───────── 管理：版本（安装包） ─────────

admin.MapGet("/releases", () =>
{
    var counts = db.GetDeviceCountsByVersion();
    var list = db.GetReleases();
    return Results.Ok(new
    {
        releases = list.Select(r => new
        {
            r.Id, r.Version, r.PackageId, r.Channel, r.Status, r.Mandatory, r.Notes, r.Files, r.UploadedAt, r.UploadedBy, r.PublishedAt,
            devices = counts.GetValueOrDefault(r.Version),
        }),
        // 不在列表里的版本（旧的 AutoUpdater 版本等）
        otherVersions = counts.Where(kv => !list.Any(r => r.Version == kv.Key))
            .OrderByDescending(kv => kv.Value).Select(kv => new { version = kv.Key, devices = kv.Value }),
        uploadTokenConfigured = uploadToken.Length > 0,
        maxUploadMB = uploadMaxBytes / 1024 / 1024,
    });
});
admin.MapGet("/errors", (string? status, string? version, string? machineId, string? q, int? days) =>
    Results.Ok(new
    {
        groups = db.GetErrorGroups(status, version, machineId, q, days ?? 0),
        retentionDays = db.GetErrorRetentionDays(),
    }));
admin.MapGet("/errors/{signature}", (string signature, int? limit) => Results.Ok(db.GetErrorReports(signature, limit ?? 200)));
admin.MapPost("/errors/{signature}/resolve", (string signature) => Reply(db.SetErrorGroupResolved(signature, true)));
admin.MapPost("/errors/{signature}/reopen", (string signature) => Reply(db.SetErrorGroupResolved(signature, false)));
admin.MapDelete("/errors/{signature}", (string signature) => Reply(db.DeleteErrorGroup(signature)));
admin.MapPut("/errors-settings", (ErrorSettings req) => Reply(db.SetErrorRetentionDays(req.RetentionDays)));
admin.MapPost("/releases", (HttpContext http, CancellationToken _) => HandleUpload(http, "admin")).DisableAntiforgery();
admin.MapPut("/releases/{id:long}", (long id, ReleaseUpdate req) => Reply(db.UpdateRelease(id, req.Channel, req.Mandatory, req.Notes)));
admin.MapPost("/releases/{id:long}/publish", (long id) => Reply(db.SetReleaseStatus(id, ReleaseStatus.Published)));
admin.MapPost("/releases/{id:long}/withdraw", (long id) => Reply(db.SetReleaseStatus(id, ReleaseStatus.Withdrawn)));
admin.MapDelete("/releases/{id:long}", (long id) => Reply(releases.Delete(id)));
// 草稿也能下载（发布前先装一次试试）
admin.MapGet("/releases/{id:long}/files/{name}", (long id, string name) =>
{
    var rel = db.GetRelease(id);
    string? path = rel == null ? null : releases.FindFile(new[] { rel }, name);
    return path == null ? Results.NotFound() : Results.File(path, "application/octet-stream", name, enableRangeProcessing: true);
});

// ───────── 打包脚本上传 ─────────

app.MapPost("/api/releases/upload", (HttpContext http, CancellationToken _) =>
{
    // 未配置 Upload:Token 时不开放
    string auth = http.Request.Headers.Authorization.ToString();
    byte[] given = SHA256.HashData(Encoding.UTF8.GetBytes(auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth[7..].Trim() : ""));
    byte[] expected = SHA256.HashData(Encoding.UTF8.GetBytes(uploadToken));
    if (uploadToken.Length == 0 || !CryptographicOperations.FixedTimeEquals(given, expected))
    {
        app.Logger.LogWarning("上传令牌不正确 {Ip}", ClientIp(http));
        return Task.FromResult(Results.Json(new { error = "上传令牌不正确（服务器需配置 Upload:Token）" }, statusCode: StatusCodes.Status401Unauthorized));
    }
    return HandleUpload(http, "script");
}).DisableAntiforgery().RequireRateLimiting("login");

// ───────── 客户端：更新 ─────────
// /updates/m/<机器码>/<文件>：按设备的更新渠道给清单（被吊销的设备拿到空清单）。客户端用的就是这个地址。
// /updates/channel/<stable|beta>/<文件>：不分设备（打包脚本取上一个版本做差量用）。
// 文件名：releases.*.json = Velopack 清单；update-policy.json = 最新版本和强制更新的最低版本；其他 = 更新包。

app.MapGet("/updates/m/{machineId}/{file}", (string machineId, string file) =>
{
    if (!machineIdPattern.IsMatch(machineId)) return Results.NotFound();
    var info = db.GetDeviceUpdateInfo(machineId);
    if (info?.Status == DeviceStatus.Revoked) return ServeUpdates(Array.Empty<Release>(), file);
    return ServeUpdates(db.GetPublishedReleases(info?.Channel ?? UpdateChannels.Stable), file);
}).RequireRateLimiting("updates");

app.MapGet("/updates/channel/{channel}/{file}", (string channel, string file) =>
    UpdateChannels.IsValid(channel) ? ServeUpdates(db.GetPublishedReleases(channel), file) : Results.NotFound()
).RequireRateLimiting("updates");

// 最新的安装程序（stable），可以直接放在网站上给新客户下载
app.MapGet("/download", () =>
{
    var rel = db.GetPublishedReleases(UpdateChannels.Stable).FirstOrDefault(r => r.Files.Any(f => f.Type == "Setup"));
    if (rel == null) return Results.NotFound(new { error = "还没有发布的安装程序" });
    string name = rel.Files.First(f => f.Type == "Setup").Name;
    string? path = releases.FindFile(new[] { rel }, name);
    return path == null ? Results.NotFound() : Results.File(path, "application/octet-stream", name, enableRangeProcessing: true);
}).RequireRateLimiting("updates");

// ───────── 公开下载页面（不需要登录） ─────────
// 2026年12月13日 /downloads/ 给客户・游客用的日文下载页面：只列出已发布到 stable 渠道的版本，只提供安装程序和免安装 zip。

app.MapGet("/downloads", (HttpContext http, IWebHostEnvironment env) =>
    http.Request.Path.Value!.EndsWith('/')
        ? Results.File(Path.Combine(env.ContentRootPath, "wwwroot", "downloads.html"), "text/html; charset=utf-8")
        : Results.Redirect(http.Request.PathBase + "/downloads/"));

app.MapGet("/downloads/api/releases", () => Results.Ok(
    db.GetPublishedReleases(UpdateChannels.Stable)
        .Select(r => new
        {
            r.Version,
            r.PublishedAt,
            r.Notes,
            Files = r.Files.Where(f => IsPublicFile(f.Type)).Select(f => new { f.Type, f.Size }).ToArray(),
        })
        .Where(r => r.Files.Length > 0)
)).RequireRateLimiting("updates");

app.MapGet("/downloads/{version}/{type}", (string version, string type) =>
{
    var rel = db.GetPublishedReleases(UpdateChannels.Stable).FirstOrDefault(r => r.Version == version);
    var file = rel?.Files.FirstOrDefault(f => IsPublicFile(f.Type) && string.Equals(f.Type, type, StringComparison.OrdinalIgnoreCase));
    if (rel == null || file == null) return Results.NotFound();
    string? path = releases.FindFile(new[] { rel }, file.Name);
    if (path == null) return Results.NotFound();
    // 各版本的安装程序文件名相同（RGBJWCAD-win-Setup.exe），下载时加上版本号以便区分
    string downloadName = file.Name.Replace("-win-", $"-{rel.Version}-win-");
    return Results.File(path, "application/octet-stream", downloadName, enableRangeProcessing: true);
}).RequireRateLimiting("updates");

static bool IsPublicFile(string type) => type is "Setup" or "Portable";

using var purgeTimer = new Timer(_ =>
{
    try { snapshots.PurgeAll(); }
    catch (Exception ex) { app.Logger.LogWarning(ex, "清理快照失败"); }
}, null, TimeSpan.FromSeconds(10), TimeSpan.FromHours(1));

app.Run();

IResult ServeUpdates(IReadOnlyList<Release> published, string file)
{
    if (file.StartsWith("releases.", StringComparison.OrdinalIgnoreCase) && file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        return Results.Text(releases.BuildFeed(published), "application/json; charset=utf-8");
    if (file.Equals("update-policy.json", StringComparison.OrdinalIgnoreCase))
        return Results.Ok(ReleaseStore.BuildPolicy(published));
    string? path = releases.FindFile(published, file);
    return path == null ? Results.NotFound() : Results.File(path, "application/octet-stream", file, enableRangeProcessing: true);
}

async Task<IResult> HandleUpload(HttpContext http, string uploadedBy)
{
    var sizeFeature = http.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
    if (sizeFeature is { IsReadOnly: false }) sizeFeature.MaxRequestBodySize = uploadMaxBytes;
    if (!http.Request.HasFormContentType) return Results.BadRequest(new { error = "请用 multipart/form-data 上传" });
    IFormCollection form;
    try
    {
        form = await http.Request.ReadFormAsync(new Microsoft.AspNetCore.Http.Features.FormOptions
        {
            MultipartBodyLengthLimit = uploadMaxBytes,
        }, http.RequestAborted);
    }
    catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
    {
        return Results.BadRequest(new { error = $"上传失败（超过 {uploadMaxBytes / 1024 / 1024} MB 或数据不完整）：{ex.Message}" });
    }
    var (id, error) = await releases.SaveUploadAsync(form.Files, Cut(form["notes"].ToString(), 4000), uploadedBy, http.RequestAborted);
    if (error != null) return Results.BadRequest(new { error });
    var rel = db.GetRelease(id)!;
    app.Logger.LogInformation("上传安装包 {Version}（{By}）", rel.Version, uploadedBy);
    return Results.Ok(new { ok = true, id, version = rel.Version });
}

IResult UserReply(string? error, string detail)
{
    if (error == null) db.Log("", "user", detail);
    return Reply(error);
}

static IResult Reply(string? error) =>
    error == null ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error });

static string Cut(string? s, int max = 100)
{
    s = (s ?? "").Trim();
    return s.Length <= max ? s : s[..max];
}

static string ClientIp(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "";

static string ResolveAdminPassword(IConfiguration config, string dataDir, out string? generatedFile)
{
    generatedFile = null;
    string? configured = config["Admin:Password"];
    if (!string.IsNullOrEmpty(configured)) return configured;

    string file = Path.Combine(dataDir, "admin-password.txt");
    if (!File.Exists(file))
        File.WriteAllText(file, Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', 'x').Replace('/', 'y'));
    generatedFile = file;
    return File.ReadAllText(file).Trim();
}

record CheckinRequest(string? MachineId, string? MachineName, string? UserName, string? AppVersion, string? Os);
record LoginRequest(string? Password);
record DeviceUpdate(string? Status, long? LevelId, string? Note, string? UpdateChannel);
record ReleaseUpdate(string? Channel, bool Mandatory, string? Notes);
record ErrorSettings(int RetentionDays);
record LevelUpdate(string? Name, string[]? Features);
