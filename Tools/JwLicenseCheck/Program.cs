// 2026年12月8日 ライセンス確認の検証ツール（開発用）。
//
// 使い方：
//   1) サーバーを検証用のデータフォルダで起動する（本番のデータでは実行しないこと：設定・端末を書き換える）
//        set DataDir=C:\temp\jwlicense-test
//        set Admin__Password=test-admin-pw
//        set ASPNETCORE_URLS=http://127.0.0.1:5199
//        dotnet run --project JwLicenseServer
//   2) dotnet run --project Tools/JwLicenseCheck -- http://127.0.0.1:5199 test-admin-pw [--slow]
//      --slow：起動後の定期再確認（停止の通知）も確認する。1 分強かかる。
//
// クライアントの公開鍵（JwLicense/LicenseDefaults.cs）とサーバーの署名鍵が対になっている必要がある。

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using JwLicense;

if (args.Length < 2)
{
    Console.WriteLine("usage: JwLicenseCheck <serverUrl> <adminPassword> [--slow]");
    return 2;
}
string serverUrl = args[0].TrimEnd('/');
string adminPassword = args[1];
bool slow = args.Contains("--slow");

int failed = 0, passed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  [" + detail + "]" : "")}");
}

string tempDir = Path.Combine(Path.GetTempPath(), "JwLicenseCheck-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tempDir);

// 検証ごとに別の機器コードを使う（サーバーには新しい端末として登録される）
const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
string NewMachine()
{
    var bytes = RandomNumberGenerator.GetBytes(20);
    var chars = bytes.Select(b => Alphabet[b % 32]).ToArray();
    return string.Join("-", Enumerable.Range(0, 4).Select(i => new string(chars, i * 5, 5)));
}

DateTimeOffset clock = DateTimeOffset.UtcNow;
LicenseOptions Options(string machine, string? url = null, HttpMessageHandler? handler = null, string? cache = null) => new()
{
    ServerUrl = url ?? serverUrl,
    PublicKey = LicenseDefaults.PublicKey,
    CacheFile = cache ?? Path.Combine(tempDir, machine + ".dat"),
    AppVersion = "check",
    HttpTimeout = TimeSpan.FromSeconds(5),
    MachineIdProvider = () => machine,
    Now = () => clock,
    HttpHandler = handler,
};
const string DeadUrl = "http://127.0.0.1:9"; // 接続できない URL（オフラインの代わり）

// ───── 管理 API ─────
var cookies = new CookieContainer();
using var admin = new HttpClient(new HttpClientHandler { CookieContainer = cookies }) { BaseAddress = new Uri(serverUrl + "/admin/") };

async Task<JsonElement> AdminGet(string path) => await admin.GetFromJsonAsync<JsonElement>(path);
async Task<long> DeviceId(string machine)
{
    var list = await AdminGet("api/devices?q=" + machine);
    return list.EnumerateArray().First(d => d.GetProperty("machineId").GetString() == machine).GetProperty("id").GetInt64();
}
async Task SetDevice(string machine, string status, long levelId)
{
    var r = await admin.PutAsJsonAsync("api/devices/" + await DeviceId(machine), new { status, levelId, note = "JwLicenseCheck" });
    r.EnsureSuccessStatusCode();
}
async Task SetSettings(string newDeviceStatus, long defaultLevelId, int tokenDays, int refreshMinutes)
{
    var r = await admin.PutAsJsonAsync("api/settings", new { newDeviceStatus, defaultLevelId, tokenDays, refreshMinutes });
    r.EnsureSuccessStatusCode();
}

try
{
    // 0. 管理画面：未ログインは拒否、誤ったパスワードは拒否
    Check("admin api requires login", (await admin.GetAsync("api/devices")).StatusCode == HttpStatusCode.Unauthorized);
    Check("admin login rejects wrong password", (await admin.PostAsJsonAsync("login", new { password = adminPassword + "x" })).StatusCode == HttpStatusCode.Unauthorized);
    Check("admin login", (await admin.PostAsJsonAsync("login", new { password = adminPassword })).IsSuccessStatusCode);

    var levels = (await AdminGet("api/levels")).EnumerateArray().ToList();
    var settings = await AdminGet("api/settings");
    long defaultLevel = settings.GetProperty("defaultLevelId").GetInt64();
    string[] defaultFeatures = levels.First(l => l.GetProperty("id").GetInt64() == defaultLevel).GetProperty("features").EnumerateArray().Select(x => x.GetString()!).ToArray();
    var otherLevel = levels.First(l => l.GetProperty("id").GetInt64() != defaultLevel);
    long otherLevelId = otherLevel.GetProperty("id").GetInt64();
    string[] otherFeatures = otherLevel.GetProperty("features").EnumerateArray().Select(x => x.GetString()!).ToArray();
    int tokenDays = settings.GetProperty("tokenDays").GetInt32();
    int refreshMinutes = settings.GetProperty("refreshMinutes").GetInt32();
    await SetSettings("allowed", defaultLevel, tokenDays, refreshMinutes);

    // 1. 機器コード
    string real = MachineId.Get();
    Check("machine code format", Regex.IsMatch(real, "^[A-Z2-9]{5}(-[A-Z2-9]{5}){3}$"), real);
    Check("machine code is stable", real == MachineId.Get());

    // 2. 新しい端末は自動で登録され、既定の級別で許可される
    string m1 = NewMachine();
    var r = await new LicenseClient(Options(m1)).CheckAsync();
    Check("new device is allowed", r.State == LicenseState.Allowed && r.Online, r.Detail);
    Check("new device gets default level features", r.Payload != null && r.Payload.Features.OrderBy(x => x).SequenceEqual(defaultFeatures.OrderBy(x => x)), string.Join(",", r.Payload?.Features ?? Array.Empty<string>()));
    Check("token lifetime follows server setting", r.Payload != null && r.Payload.ExpiresAt - r.Payload.IssuedAt == tokenDays * 86400L);

    // 3. オフライン：前回の結果を期限まで使う
    r = await new LicenseClient(Options(m1, DeadUrl)).CheckAsync();
    Check("offline uses cached result", r.State == LicenseState.Allowed && !r.Online, r.Detail);

    clock = DateTimeOffset.UtcNow.AddDays(tokenDays).AddHours(1);
    r = await new LicenseClient(Options(m1, DeadUrl)).CheckAsync();
    Check("offline after expiry is blocked", r.State == LicenseState.Unreachable, r.Detail);

    // 期限切れでも、オンラインなら（時計が進んでいても）許可される
    r = await new LicenseClient(Options(m1)).CheckAsync();
    Check("online ignores local clock", r.State == LicenseState.Allowed && r.Online, r.Detail);
    clock = DateTimeOffset.UtcNow;
    await new LicenseClient(Options(m1)).CheckAsync(); // 時計を直した後、オンラインで確認し直す（以降の検証の前提）

    // 4. 時計を戻すとオフラインでは使えない
    string m2 = NewMachine();
    clock = DateTimeOffset.UtcNow.AddDays(3);
    await new LicenseClient(Options(m2)).CheckAsync();              // オンライン（LastSeen = 3 日後）
    r = await new LicenseClient(Options(m2, DeadUrl)).CheckAsync(); // オフライン、時計はそのまま
    Check("offline with advanced clock (within lifetime)", r.State == LicenseState.Allowed, r.Detail);
    clock = DateTimeOffset.UtcNow.AddDays(1);
    r = await new LicenseClient(Options(m2, DeadUrl)).CheckAsync();
    Check("offline after clock moved back is blocked", r.State == LicenseState.Unreachable, r.Detail);
    clock = DateTimeOffset.UtcNow.AddDays(-2);
    r = await new LicenseClient(Options(m2, DeadUrl)).CheckAsync();
    Check("offline with clock before issue time is blocked", r.State == LicenseState.Unreachable, r.Detail);
    clock = DateTimeOffset.UtcNow;

    // 5. 初回でサーバーに接続できない
    r = await new LicenseClient(Options(NewMachine(), DeadUrl)).CheckAsync();
    Check("first run offline is blocked", r.State == LicenseState.Unreachable, r.Detail);

    // 6. 保存した結果は他の PC では使えない
    string m3 = NewMachine();
    r = await new LicenseClient(Options(m3, DeadUrl, cache: Path.Combine(tempDir, m1 + ".dat"))).CheckAsync();
    Check("cache copied to another machine is rejected", r.State == LicenseState.Unreachable, r.Detail);

    // 7. 偽のサーバー（別の鍵で署名）・他の PC 向けの応答は受け付けない
    using (var fakeKey = ECDsa.Create(ECCurve.NamedCurves.nistP256))
    {
        string m4 = NewMachine();
        string forged = Forge(fakeKey, m4, "allowed");
        r = await new LicenseClient(Options(m4, handler: new StubHandler(forged))).CheckAsync();
        Check("forged server response is rejected", r.State == LicenseState.Unreachable, r.Detail);

        // 許可済みの端末でも、偽の「許可」で停止を上書きできない（下の 8 で確認するため、ここでは保存結果が変わらないこと）
        r = await new LicenseClient(Options(m1, handler: new StubHandler(Forge(fakeKey, m1, "allowed", new[] { "parse", "csv", "batch", "3d", "color", "extra" })))).CheckAsync();
        Check("forged response does not replace cached result", r.State == LicenseState.Allowed && !r.Online && !r.Payload!.Features.Contains("extra"), r.Detail);
    }
    {
        // 本物の署名だが他の PC 向け
        string m5 = NewMachine();
        string tokenOfM1 = await RawToken(m1);
        r = await new LicenseClient(Options(m5, handler: new StubHandler(tokenOfM1))).CheckAsync();
        Check("response for another machine is rejected", r.State == LicenseState.Unreachable, r.Detail);
        Check("tampered token fails verification", LicenseToken.Verify(Tamper(tokenOfM1), LicenseDefaults.PublicKey) == null);
        Check("genuine token verifies", LicenseToken.Verify(tokenOfM1, LicenseDefaults.PublicKey)?.MachineId == m1);
    }

    // 8. 停止：オンラインならすぐ、オフラインでも（一度知ったら）停止のまま
    await SetDevice(m1, "revoked", defaultLevel);
    r = await new LicenseClient(Options(m1, DeadUrl)).CheckAsync();
    Check("revoked but not yet seen: offline still uses old result", r.State == LicenseState.Allowed && !r.Online, r.Detail);
    r = await new LicenseClient(Options(m1)).CheckAsync();
    Check("revoked device is blocked online", r.State == LicenseState.Revoked && r.Online, r.Detail);
    Check("revoked token carries no features", r.Payload != null && r.Payload.Features.Length == 0);
    r = await new LicenseClient(Options(m1, DeadUrl)).CheckAsync();
    Check("revoked device stays blocked offline", r.State == LicenseState.Revoked && !r.Online, r.Detail);

    // 9. 復帰と級別の変更
    await SetDevice(m1, "allowed", otherLevelId);
    r = await new LicenseClient(Options(m1)).CheckAsync();
    Check("restored device is allowed", r.State == LicenseState.Allowed, r.Detail);
    Check("level change takes effect", r.Payload != null && r.Payload.Features.OrderBy(x => x).SequenceEqual(otherFeatures.OrderBy(x => x)), string.Join(",", r.Payload?.Features ?? Array.Empty<string>()));

    // 10. 新しい端末を「承認待ち」にする設定
    await SetSettings("pending", defaultLevel, tokenDays, refreshMinutes);
    string m6 = NewMachine();
    r = await new LicenseClient(Options(m6)).CheckAsync();
    Check("new device is pending when approval is required", r.State == LicenseState.Pending, r.Detail);
    r = await new LicenseClient(Options(m1)).CheckAsync();
    Check("existing device is unaffected by the new-device setting", r.State == LicenseState.Allowed, r.Detail);
    await SetDevice(m6, "allowed", defaultLevel);
    r = await new LicenseClient(Options(m6)).CheckAsync();
    Check("approved device is allowed", r.State == LicenseState.Allowed, r.Detail);
    await SetSettings("allowed", defaultLevel, tokenDays, refreshMinutes);

    // 11. サーバーの入力チェック
    using (var http = new HttpClient())
    {
        var bad = await http.PostAsJsonAsync(serverUrl + "/api/checkin", new { machineId = "<script>alert(1)</script>" });
        Check("server rejects malformed machine code", bad.StatusCode == HttpStatusCode.BadRequest);
    }

    // 12. LicenseManager：機能の可否と、起動後の再確認
    string m7 = NewMachine();
    LicenseManager.Configure(Options(m7));
    Check("Has() is false before the first check", !LicenseManager.Has(Features.Parse));
    await LicenseManager.CheckAsync();
    Check("Has() follows the level", defaultFeatures.All(LicenseManager.Has) && !LicenseManager.Has("no-such-feature"));
    await SetDevice(m7, "allowed", otherLevelId);
    await LicenseManager.CheckAsync();
    Check("Has() follows a level change", Features_All().All(f => LicenseManager.Has(f) == otherFeatures.Contains(f)));

    if (slow)
    {
        await SetSettings("allowed", defaultLevel, tokenDays, 1); // 1 分ごとに再確認
        await LicenseManager.CheckAsync();
        var blocked = new TaskCompletionSource<LicenseResult>();
        LicenseManager.Blocked += x => blocked.TrySetResult(x);
        LicenseManager.StartBackgroundRefresh();
        await SetDevice(m7, "revoked", defaultLevel);
        Console.WriteLine("…waiting for the background refresh (about 1 minute)");
        var done = await Task.WhenAny(blocked.Task, Task.Delay(TimeSpan.FromSeconds(100)));
        Check("background refresh reports revocation", done == blocked.Task && blocked.Task.Result.State == LicenseState.Revoked);
        Check("Has() is false after revocation", !LicenseManager.Has(Features.Parse));
        LicenseManager.StopBackgroundRefresh();
        await SetSettings("allowed", defaultLevel, tokenDays, refreshMinutes);
    }
}
catch (Exception ex)
{
    failed++;
    Console.WriteLine("ERROR  " + ex);
}
finally
{
    try { Directory.Delete(tempDir, true); } catch (IOException) { }
}

Console.WriteLine($"\n{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

// ───── 補助 ─────

static string[] Features_All() => new[] { Features.Parse, Features.Csv, Features.Batch, Features.View3D, Features.Color };

async Task<string> RawToken(string machine)
{
    using var http = new HttpClient();
    var res = await http.PostAsJsonAsync(serverUrl + "/api/checkin", new { machineId = machine, machineName = "check", userName = "check", appVersion = "check", os = "check" });
    res.EnsureSuccessStatusCode();
    return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
}

static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

static string Forge(ECDsa key, string machine, string status, string[]? features = null)
{
    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { mid = machine, st = status, lv = "forged", ft = features ?? new[] { "parse" }, iat = now, exp = now + 86400 * 365, rf = 60 });
    return B64(body) + "." + B64(key.SignData(body, HashAlgorithmName.SHA256));
}

/// <summary>本物のトークンの内容だけ書き換える（revoked → allowed 相当。署名はそのまま）。</summary>
static string Tamper(string token)
{
    var parts = token.Split('.');
    string json = Encoding.UTF8.GetString(LicenseToken.FromBase64Url(parts[0]));
    return B64(Encoding.UTF8.GetBytes(json.Replace("\"rf\":", "\"x\":1,\"rf\":"))) + "." + parts[1];
}

sealed class StubHandler : HttpMessageHandler
{
    private readonly string _token;
    public StubHandler(string token) => _token = token;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { token = _token }) });
}
