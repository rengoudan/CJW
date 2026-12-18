// 2026年12月19日 在线记录・业务数据抓取・推送 的联调工具（开发用，不随产品发布）。
//
// 用法（只对测试用的数据目录运行，会登记设备、写入快照）：
//   1) 启动测试服务端（参见 Tools/JwLicenseCheck/Program.cs 开头）
//   2) dotnet run --project Tools/JwSupportCheck -- http://127.0.0.1:5199 test-admin-pw <jwdata.db 的路径> [--sqlserver]
//      数据库会先复制到临时目录，原文件只读。--sqlserver：再用 LocalDB 测试 SQL Server 来源（建一个临时库，结束时删除）。

using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using JwData;
using JwLicense;
using JwSharedConfig;
using JwSharedConfig.Config;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

if (args is ["child", var childUrl, var childMachine, var childState])
{
    // 子进程：模拟客户端。标准输入收到一行就正常退出；被结束进程 = 异常结束
    var child = new DeviceAgent(Options(childUrl, childMachine, childState));
    child.Start();
    Console.WriteLine(child.SessionId);
    Console.ReadLine();
    return 0; // ProcessExit 里通知服务器
}
if (args.Length < 3)
{
    Console.WriteLine("usage: JwSupportCheck <serverUrl> <adminPassword> <jwdata.db> [--sqlserver]");
    return 2;
}

int passed = 0, failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? "  [" + detail + "]" : "")}");
}

string root = Path.Combine(Path.GetTempPath(), "JwSupportCheck-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(root);
Environment.SetEnvironmentVariable(AppDataPaths.DataDirEnvironmentVariable, Path.Combine(root, "data"));

string serverUrl = args[0].TrimEnd('/');
using var admin = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(serverUrl + "/admin/") };
async Task<JsonElement> Get(string path) => await admin.GetFromJsonAsync<JsonElement>(path);
async Task<bool> Post(string path, object? body = null) => (await admin.PostAsJsonAsync(path, body ?? new { })).IsSuccessStatusCode;
async Task<JsonElement> Detail(long id) => await Get($"api/devices/{id}/detail");
async Task<long> DeviceId(string machine) =>
    (await Get("api/devices?q=" + machine)).EnumerateArray().Select(d => d.GetProperty("id").GetInt64()).FirstOrDefault();
async Task<bool> Until(Func<Task<bool>> test, int seconds = 30)
{
    for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; await Task.Delay(300))
        if (await test()) return true;
    return false;
}

try
{
    Check("admin login", (await admin.PostAsJsonAsync("login", new { password = args[1] })).IsSuccessStatusCode);

    // 来源数据：复制一份，更新到最新结构
    File.Copy(args[2], AppDataPaths.SqliteFile);
    if (SqliteDatabase.Check().Status == SqliteDatabase.Status.NeedsUpgrade) SqliteDatabase.Migrate();
    SqliteConnection.ClearAllPools();
    AppConfigManager.Current.Csv.Kongjing = 17.5;
    AppConfigManager.Current.Database.Server = "secret-server";
    AppConfigManager.Save();
    string floorId;
    using (var c = OpenDb(AppDataPaths.SqliteFile)) floorId = Scalar(c, "SELECT Id FROM JwProjectSubDatas LIMIT 1") as string ?? "";
    string drawing = Path.Combine(root, "１階 伏図.jww");
    File.WriteAllBytes(drawing, RandomNumberGenerator.GetBytes(9_000_000)); // 压缩不了：要分成几块上传
    DrawingArchive.Save(floorId, drawing);
    string before = Dump(AppDataPaths.SqliteFile);

    using var net = new Switch(new Uri(serverUrl));
    string a = NewMachine(), b = NewMachine();
    bool allow = false;
    int confirms = 0;
    bool accept = true;
    AppDataPaths.VerifyInfo? imported = null;

    var oa = Options(net.Url, a, Path.Combine(root, "a"));
    oa.AllowCapture = () => allow;
    oa.Summary = () => Task.FromResult<Dictionary<string, long>?>(new() { ["projects"] = 3 });
    oa.BuildPackage = (drawings, file) => Task.Run(() =>
    {
        using var ctx = DbContextFactoryBuilder.CreateFactory()!.CreateDbContext();
        SupportPackage.Build(ctx, file, drawings, "1.0.0", "local");
    });
    var ob = Options(net.Url, b, Path.Combine(root, "b"));
    ob.ConfirmPush = _ => { confirms++; return Task.FromResult(accept); };
    ob.ImportPush = (offer, zip) => Task.Run(() => { imported = SupportPackage.Import(zip, offer.SourceName); });

    // 1. 在线、汇总、断网中断
    var agentA = new DeviceAgent(oa);
    agentA.Start();
    Check("device registers and is online", await Until(async () => await DeviceId(a) is var i && i != 0 && (await Detail(i)).GetProperty("presence").GetProperty("online").GetBoolean()));
    long idA = await DeviceId(a);
    Check("summary uploaded", (await Detail(idA)).GetProperty("summary").GetProperty("projects").GetInt64() == 3);
    net.Enabled = false;
    await Task.Delay(5000);
    net.Enabled = true;
    Check("offline period recorded after reconnect", await Until(async () =>
        (await Detail(idA)).GetProperty("sessions")[0].GetProperty("gaps").EnumerateArray().Any(g => g.GetProperty("kind").GetString() == "offline")));
    Check("still one session", (await Detail(idA)).GetProperty("sessions").GetArrayLength() == 1);

    // 2. 抓取：没有许可时拒绝；上传中断后续传
    Check("capture refused without permission", !await Post($"api/devices/{idA}/capture", new { includeDrawings = true }));
    allow = true;
    Check("permission shown", await Until(async () => (await Detail(idA)).GetProperty("presence").GetProperty("allowCapture").GetBoolean()));
    net.BytesPerSecond = 3_000_000;
    Check("capture requested", await Post($"api/devices/{idA}/capture", new { includeDrawings = true }));
    Check("only one capture at a time", !await Post($"api/devices/{idA}/capture", new { includeDrawings = true }));
    bool partial = await Until(async () => (await Detail(idA)).GetProperty("snapshots")[0] is var s && s.GetProperty("status").GetString() == "uploading" && s.GetProperty("received").GetInt64() > 0);
    net.Enabled = false;
    net.BytesPerSecond = 0;
    await Task.Delay(2000);
    long kept = (await Detail(idA)).GetProperty("snapshots")[0].GetProperty("received").GetInt64();
    net.Enabled = true;
    Check("capture completes after interruption", await Until(async () => (await Detail(idA)).GetProperty("snapshots")[0].GetProperty("status").GetString() == "ready", 60), $"interrupted at {kept}, partial={partial}");
    string snap = (await Detail(idA)).GetProperty("snapshots")[0].GetProperty("id").GetString()!;

    string zipFile = Path.Combine(root, "download.zip"), unzipped = Path.Combine(root, "unzipped");
    await File.WriteAllBytesAsync(zipFile, await admin.GetByteArrayAsync($"api/snapshots/{snap}/file"));
    ZipFile.ExtractToDirectory(zipFile, unzipped);
    Check("snapshot has identical data in the same order", Dump(Path.Combine(unzipped, "jwdata.db")) == before);
    Check("snapshot contains no connection info", !File.ReadAllText(Path.Combine(unzipped, "settings.json")).Contains("secret-server"));
    Check("drawing included unchanged", File.ReadAllBytes(Path.Combine(unzipped, "drawings", floorId, Path.GetFileName(drawing))).SequenceEqual(File.ReadAllBytes(drawing)));
    var projects = await Get($"api/snapshots/{snap}/projects");
    Check("admin can view projects", projects.GetProperty("projects").GetArrayLength() > 0 && projects.GetProperty("customers")[0].GetProperty("companyName").GetString()!.Length > 0);
    var floor = await Get($"api/snapshots/{snap}/floors/{floorId}");
    Check("admin can view beams and holes", floor.GetProperty("beams").GetArrayLength() > 0 && floor.GetProperty("holes").GetArrayLength() > 0,
        $"{floor.GetProperty("beams").GetArrayLength()} beams, {floor.GetProperty("holes").GetArrayLength()} holes");

    // 3. 推送：只能发给测试设备；导入到独立的文件夹
    var agentB = new DeviceAgent(ob);
    agentB.Start();
    await Until(async () => await DeviceId(b) != 0);
    long idB = await DeviceId(b);
    Check("push refused for non-test device", !await Post($"api/snapshots/{snap}/push", new { deviceId = idB }));
    await admin.PutAsJsonAsync($"api/devices/{idB}/test", new { isTest = true });
    async Task<string> PushStatus() => (await Detail(idB)).GetProperty("pushes")[0].GetProperty("status").GetString()!;
    accept = false;
    Check("push accepted for test device", await Post($"api/snapshots/{snap}/push", new { deviceId = idB }));
    Check("declined push", await Until(async () => await PushStatus() == "declined") && imported == null);
    accept = true;
    confirms = 0;
    await Post($"api/snapshots/{snap}/push", new { deviceId = idB });
    Check("imported push", await Until(async () => await PushStatus() is "imported" or "failed") && await PushStatus() == "imported",
        (await Detail(idB)).GetProperty("pushes")[0].GetProperty("error").GetString()!);
    Check("asked once", confirms == 1);
    if (imported != null)
    {
        Check("imported data identical", Dump(Path.Combine(imported.Directory, "jwdata.db")) == before);
        var cfg = new JsonConfigProvider(Path.Combine(imported.Directory, "appconfig.json")).Load();
        Check("source settings applied, output folder separate", cfg.Csv.Kongjing == 17.5 && cfg.Ui.ExportRoot!.StartsWith(imported.Directory) && !cfg.Database.IsRemote && cfg.Database.Server == "");
        Check("imported drawing", File.Exists(Path.Combine(imported.Directory, "drawings", floorId, Path.GetFileName(drawing))));
        Check("original database untouched", Dump(AppDataPaths.SqliteFile) == before && AppDataPaths.Verify == null);
        Check("listed for switching", AppDataPaths.ListVerifyData().Count == 1);
    }

    // 4. 更新版本的数据不导入
    using (var c = OpenDb(Path.Combine(unzipped, "jwdata.db"), SqliteOpenMode.ReadWrite))
        Scalar(c, "INSERT INTO __EFMigrationsHistory VALUES('29990101000000_future', '99.0')");
    string newer = Path.Combine(root, "newer.zip");
    ZipFile.CreateFromDirectory(unzipped, newer);
    string error = "";
    try { SupportPackage.Import(newer, "x"); } catch (InvalidDataException ex) { error = ex.Message; }
    Check("newer data refused", error.Length > 0 && AppDataPaths.ListVerifyData().Count == 1, error);

    // 5. 退出・强制结束・断网时启动并退出
    agentA.Stop();
    Check("normal exit", (await Detail(idA)).GetProperty("sessions")[0].GetProperty("state").GetString() == "exit");
    string m = NewMachine(), state = Path.Combine(root, "c");
    var p1 = StartChild(net.Url, m, state);
    await Until(async () => await DeviceId(m) != 0);
    long idM = await DeviceId(m);
    p1.Process.StandardInput.WriteLine();
    p1.Process.WaitForExit();
    Check("process exit is reported", (await Detail(idM)).GetProperty("sessions")[0].GetProperty("state").GetString() == "exit");
    var p2 = StartChild(net.Url, m, state);
    await Until(async () => (await Detail(idM)).GetProperty("sessions").GetArrayLength() == 2);
    p2.Process.Kill();
    p2.Process.WaitForExit();
    net.Enabled = false;
    var p3 = StartChild(net.Url, m, state);
    await Task.Delay(4000);
    var exitWatch = Stopwatch.StartNew();
    p3.Process.StandardInput.WriteLine();
    p3.Process.WaitForExit();
    Check("exit is quick while offline", exitWatch.Elapsed < TimeSpan.FromSeconds(2), exitWatch.ElapsedMilliseconds + " ms");
    net.Enabled = true;
    var p4 = StartChild(net.Url, m, state);
    Check("crash and offline run reported later", await Until(async () =>
    {
        var list = (await Detail(idM)).GetProperty("sessions").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetString()!);
        return list.TryGetValue(p2.Session, out var crash) && crash.GetProperty("state").GetString() == "crash"
            && list.TryGetValue(p3.Session, out var off) && off.GetProperty("state").GetString() == "exit" && off.GetProperty("gaps").GetArrayLength() == 1
            && list.TryGetValue(p4.Session, out var on) && on.GetProperty("state").GetString() == "online";
    }));
    Check("journal cleaned", Directory.GetFiles(state, "session-*.json").Length == 1);
    p4.Process.Kill();

    // 6. 删除设备：快照也删除
    agentB.Stop();
    await admin.DeleteAsync($"api/devices/{idA}");
    Check("snapshot deleted with device", (await admin.GetAsync($"api/snapshots/{snap}/projects")).StatusCode == HttpStatusCode.NotFound);

    // 7. SQL Server 来源
    if (args.Contains("--sqlserver"))
    {
        string cs = $@"Server=(localdb)\MSSQLLocalDB;Database=JwSupportCheck_{Guid.NewGuid().ToString("N")[..8]};Trusted_Connection=True;TrustServerCertificate=True";
        using var sql = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.SqlServer, cs));
        try
        {
            sql.Database.Migrate();
            using (var src = DbContextFactoryBuilder.CreateFactory()!.CreateDbContext()) FillSqlServer(src, sql);
            string copy = Path.Combine(root, "from-sqlserver.db");
            using (var fresh = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.SqlServer, cs))) DatabaseSnapshot.Export(fresh, copy);
            string expected = Dump(AppDataPaths.SqliteFile, sqlServer: true), actual = Dump(copy, sqlServer: true);
            Check("SQL Server export identical", expected == actual, FirstDifference(expected, actual));
            Check("SQL Server export opens as current version", SqliteDatabase.Check(copy).Status == SqliteDatabase.Status.Ready);
        }
        finally { sql.Database.EnsureDeleted(); }
    }
}
catch (Exception ex) { Check("no exception", false, ex.ToString()); }
finally
{
    SqliteConnection.ClearAllPools();
    try { Directory.Delete(root, recursive: true); } catch (IOException) { Console.WriteLine("temp left: " + root); }
}
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

static DeviceAgentOptions Options(string url, string machine, string state) => new()
{
    ServerUrl = url, MachineIdProvider = () => machine, AppVersion = "1.0.0", StateDirectory = state, Database = () => "local",
    Interval = TimeSpan.FromSeconds(1), GapThreshold = TimeSpan.FromSeconds(2),
};

static (Process Process, string Session) StartChild(string url, string machine, string state)
{
    var info = new ProcessStartInfo(Environment.ProcessPath!) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
    foreach (var x in new[] { "child", url, machine, state }) info.ArgumentList.Add(x);
    var p = Process.Start(info)!;
    return (p, p.StandardOutput.ReadLine()!);
}

static string NewMachine()
{
    const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    var chars = RandomNumberGenerator.GetBytes(20).Select(x => alphabet[x % 32]).ToArray();
    return string.Join("-", Enumerable.Range(0, 4).Select(i => new string(chars, i * 5, 5)));
}

static SqliteConnection OpenDb(string file, SqliteOpenMode mode = SqliteOpenMode.ReadOnly)
{
    var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = mode, Pooling = false }.ToString());
    c.Open();
    return c;
}

static object? Scalar(SqliteConnection c, string sql)
{
    using var cmd = c.CreateCommand();
    cmd.CommandText = sql;
    return cmd.ExecuteScalar();
}

// 全部业务表的内容，按 rowid 顺序（顺序不同也算不一致）。列按名称排序，和建表时的列顺序无关
static string Dump(string file, bool sqlServer = false)
{
    using var c = OpenDb(file);
    var tables = new List<string>();
    using (var cmd = c.CreateCommand())
    {
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE 'Jw%' ORDER BY name";
        using var r = cmd.ExecuteReader();
        while (r.Read()) tables.Add(r.GetString(0));
    }
    var sb = new System.Text.StringBuilder();
    foreach (var t in tables)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT * FROM {t} ORDER BY rowid";
        using var r = cmd.ExecuteReader();
        var order = Enumerable.Range(0, r.FieldCount).OrderBy(r.GetName, StringComparer.Ordinal).ToArray();
        sb.Append("# ").Append(t).Append('\n');
        while (r.Read())
        {
            foreach (int i in order)
                sb.Append(r.GetName(i)).Append('=').Append(r.GetValue(i) switch
                {
                    byte[] bytes => Convert.ToHexString(bytes),
                    double d => d.ToString("R"),
                    var v => v.ToString(),
                }).Append('|');
            sb.Append('\n');
        }
    }
    return sb.ToString();
}

static string FirstDifference(string x, string y)
{
    if (x == y) return "";
    var (p, q) = (x.Split('\n'), y.Split('\n'));
    int i = Enumerable.Range(0, Math.Min(p.Length, q.Length)).FirstOrDefault(n => p[n] != q[n], -1);
    return i < 0 ? $"rows {p.Length} / {q.Length}" : $"line {i}:\n  {p[i]}\n  {q[i]}";
}

// 把 SQLite 的内容原样放进 SQL Server（保留数值主键）
static void FillSqlServer(JwDataContext from, JwDataContext to)
{
    var fill = new Action<JwDataContext, JwDataContext>(Fill<JwCore.JwCustomerData>).Method.GetGenericMethodDefinition();
    var rest = from.Model.GetEntityTypes().ToList();
    to.Database.OpenConnection();
    while (rest.Count > 0)
        foreach (var e in rest.Where(e => e.GetForeignKeys().All(f => f.PrincipalEntityType == e || !rest.Contains(f.PrincipalEntityType))).ToList())
        {
            fill.MakeGenericMethod(e.ClrType).Invoke(null, new object[] { from, to });
            rest.Remove(e);
        }
}

static void Fill<T>(JwDataContext from, JwDataContext to) where T : class
{
    var type = to.Model.FindEntityType(typeof(T))!;
    bool identity = type.FindPrimaryKey()!.Properties[0].ClrType != typeof(string);
#pragma warning disable EF1002 // 表名来自模型
    if (identity) to.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [{type.GetTableName()}] ON");
    foreach (var row in from.Set<T>().AsNoTracking().ToList())
    {
        to.Entry(row).State = EntityState.Added;
        to.SaveChanges();
        to.Entry(row).State = EntityState.Detached;
    }
    if (identity) to.Database.ExecuteSqlRaw($"SET IDENTITY_INSERT [{type.GetTableName()}] OFF");
#pragma warning restore EF1002
}

/// <summary>可以断开的 TCP 转发（模拟断网・慢速网络）。</summary>
sealed class Switch : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Uri _target;
    private readonly List<TcpClient> _open = new();
    private volatile bool _enabled = true;

    public Switch(Uri target)
    {
        _target = target;
        _listener.Start();
        _ = Task.Run(AcceptAsync);
    }

    public string Url => "http://127.0.0.1:" + ((IPEndPoint)_listener.LocalEndpoint).Port;
    public volatile int BytesPerSecond;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (value) return;
            lock (_open) { foreach (var c in _open) c.Close(); _open.Clear(); }
        }
    }

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); } catch { return; }
            if (!_enabled) { client.Close(); continue; }
            var server = new TcpClient();
            try { await server.ConnectAsync(_target.Host, _target.Port); } catch { client.Close(); continue; }
            lock (_open) { _open.Add(client); _open.Add(server); }
            _ = Pump(client, server, true);
            _ = Pump(server, client, false);
        }
    }

    private async Task Pump(TcpClient from, TcpClient to, bool upload)
    {
        var buffer = new byte[65536];
        try
        {
            var (input, output) = (from.GetStream(), to.GetStream());
            int n;
            while ((n = await input.ReadAsync(buffer)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, n));
                if (upload && BytesPerSecond > 0) await Task.Delay(n * 1000 / BytesPerSecond);
            }
        }
        catch { /* 断开 */ }
        from.Close();
        to.Close();
    }

    public void Dispose() => _listener.Stop();
}
