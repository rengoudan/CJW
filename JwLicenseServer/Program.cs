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
// ・/admin/             管理页面（设备・级别・设置）。需要管理员密码。
// 配置见 appsettings.json：DataDir（数据目录）、PathBase（部署在子路径时）、TrustProxy（在反向代理后面时）、Admin:Password。

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

string dataDir = Path.GetFullPath(config["DataDir"] ?? "App_Data", builder.Environment.ContentRootPath);
Directory.CreateDirectory(dataDir);

var db = new Db(Path.Combine(dataDir, "license.db"));
var signer = new TokenSigner(Path.Combine(dataDir, "signing-key.pem"));
byte[] adminPasswordHash = SHA256.HashData(Encoding.UTF8.GetBytes(ResolveAdminPassword(config, dataDir, out string? passwordFile)));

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

// ───────── 管理：登录 ─────────

app.MapGet("/", () => Results.Redirect("admin/"));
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
admin.MapPut("/devices/{id:long}", (long id, DeviceUpdate req) => Reply(db.UpdateDevice(id, req.Status, req.LevelId, req.Note)));
admin.MapDelete("/devices/{id:long}", (long id) => Reply(db.DeleteDevice(id)));

admin.MapGet("/levels", () => Results.Ok(db.GetLevels()));
admin.MapPost("/levels", (LevelUpdate req) => Reply(db.SaveLevel(null, req.Name, req.Features)));
admin.MapPut("/levels/{id:long}", (long id, LevelUpdate req) => Reply(db.SaveLevel(id, req.Name, req.Features)));
admin.MapDelete("/levels/{id:long}", (long id) => Reply(db.DeleteLevel(id)));

admin.MapGet("/settings", () => Results.Ok(db.GetSettings()));
admin.MapPut("/settings", (Settings req) => Reply(db.SaveSettings(req)));

admin.MapGet("/events", (int? limit) => Results.Ok(db.GetEvents(limit ?? 200)));

app.Run();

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
record DeviceUpdate(string? Status, long? LevelId, string? Note);
record LevelUpdate(string? Name, string[]? Features);
