// 2026年12月24日 开发用：把实体类（JwCore）的表结构同步到 SQL Server。用法见 README.md。
// 只处理表结构，不搬业务数据。核心软件不引用这个项目。

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using JwData;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

const string ConnectionVariable = "JW_SQLSERVER_CONNECTION";
Console.OutputEncoding = Encoding.UTF8;

try
{
    return args switch
    {
        ["status"] => Status(),
        ["add", var name] => Add(name),
        ["update", .. var options] when options.All(o => o is "--yes" or "--allow-drop") =>
            Update(options.Contains("--yes"), options.Contains("--allow-drop")),
        ["snapshot-read", .. var options] when options.All(o => o is "--yes") => SnapshotRead(options.Contains("--yes")),
        _ => Usage(),
    };
}
catch (Exception ex)
{
    return Fail(ex.Message);
}

static int Usage()
{
    Console.WriteLine($"""
        用法（在仓库根目录运行）：
          dotnet run --project Tools/JwDbMigrate -- status                          查看实体类・迁移・服务器是否一致（只读）
          dotnet run --project Tools/JwDbMigrate -- add <名称>                      实体类改动后，生成 SQL Server／SQLite 的迁移
          dotnet run --project Tools/JwDbMigrate -- update [--yes] [--allow-drop]   同步到服务器（没有数据库时自动创建）
          dotnet run --project Tools/JwDbMigrate -- snapshot-read [--yes]           让读取不等待别人的写入（只需一次，没有人使用时执行）
        连接字符串用环境变量 {ConnectionVariable} 指定。
        """);
    return 2;
}

static int Fail(string message)
{
    Console.Error.WriteLine("错误：" + message);
    return 1;
}

static int Status()
{
    foreach (var (label, _, options) in Providers())
    {
        using var ctx = new JwDataContext(options);
        Console.WriteLine($"{label,-10} 实体类与迁移：{(ctx.Database.HasPendingModelChanges() ? "有改动未生成迁移（用 add 生成）" : "一致")}");
    }
    if (Connection() is not { } cs)
    {
        Console.WriteLine($"未设置 {ConnectionVariable}，跳过服务器检查。");
        return 0;
    }
    Console.WriteLine("服务器：" + Target(cs));
    var state = SqlServerDatabase.Check(cs);
    if (!Describe(state, cs)) return 1;
    if (state.Status != SqlServerDatabase.Status.DatabaseMissing) DescribeSnapshotRead(cs);
    return 0;
}

// 由本工具或客户端创建的数据库默认已开启；事先手动建好的空库通常没有开启
static bool DescribeSnapshotRead(string cs)
{
    bool on = SqlServerDatabase.IsSnapshotReadOn(cs);
    Console.WriteLine(on ? "并发读取：已开启（读取不等待别人的写入）。" : "并发读取：未开启。别人取込图纸时，读取会等待。建议运行 snapshot-read。");
    return on;
}

static int SnapshotRead(bool yes)
{
    if (Connection() is not { } cs) return Fail($"请先设置环境变量 {ConnectionVariable}。");
    Console.WriteLine("服务器：" + Target(cs));
    if (DescribeSnapshotRead(cs)) return 0;
    if (!yes)
    {
        if (Console.IsInputRedirected) return Fail("无法询问确认，请加 --yes。");
        Console.Write("所有客户端和 JwLicenseServer 都已关闭？现在开启？(y/N) ");
        if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase)) return Fail("已取消，服务器没有变化。");
    }
    try { SqlServerDatabase.EnableSnapshotRead(cs); }
    catch (SqlException ex) { return Fail("没有开启，服务器没有变化。请关闭所有客户端和 JwLicenseServer 后再试。\n" + ex.Message); }
    return DescribeSnapshotRead(cs) ? 0 : 1;
}

static int Add(string name)
{
    if (!Regex.IsMatch(name, @"^[A-Za-z][A-Za-z0-9_-]*$")) return Fail("迁移名称只能用英文字母、数字、- 和 _，并以字母开头。");

    bool any = false;
    foreach (var (label, project, options) in Providers())
    {
        using (var ctx = new JwDataContext(options))
            if (!ctx.Database.HasPendingModelChanges())
            {
                Console.WriteLine($"{label}：实体类没有改动，不需要生成。");
                continue;
            }
        Console.WriteLine($"{label}：生成迁移 {name} …");
        string dir = Path.Combine(RepositoryRoot(), project);
        var info = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        foreach (var a in new[] { "ef", "migrations", "add", name, "--project", dir, "--startup-project", dir, "--output-dir", "Migrations" })
            info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        process.WaitForExit();
        if (process.ExitCode != 0)
            return Fail($"{label} 的迁移生成失败（未安装 dotnet-ef 时：dotnet tool install -g dotnet-ef）。修正后可用同一名称再运行，已生成的一方会自动跳过。");
        any = true;
    }
    if (any) Console.WriteLine("已生成。请先检查内容（改列名会变成「删除旧列＋新增列」，旧数据会丢失），再运行 update。");
    return 0;
}

static int Update(bool yes, bool allowDrop)
{
    if (Connection() is not { } cs) return Fail($"请先设置环境变量 {ConnectionVariable}。");

    using var ctx = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.SqlServer, cs));
    if (ctx.Database.HasPendingModelChanges()) return Fail("实体类有改动，但还没有生成迁移。请先运行 add <名称>。");

    Console.WriteLine("服务器：" + Target(cs));
    var before = SqlServerDatabase.Check(cs);
    if (!Describe(before, cs)) return 1;
    if (before.Status != SqlServerDatabase.Status.DatabaseMissing) DescribeSnapshotRead(cs);
    if (before.Status == SqlServerDatabase.Status.Ready) return 0;

    if (before.Status == SqlServerDatabase.Status.NeedsUpgrade)
    {
        var drops = Drops(ctx);
        foreach (var d in drops) Console.WriteLine("  会丢失数据：" + d);
        if (drops.Count > 0 && !allowDrop) return Fail("待执行的迁移会删除列或表，已停止，服务器没有变化。确认无误后加 --allow-drop。");
    }
    if (!yes)
    {
        if (Console.IsInputRedirected) return Fail("无法询问确认，请加 --yes。");
        Console.Write("执行同步？(y/N) ");
        if (!string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase)) return Fail("已取消，服务器没有变化。");
    }

    SqlServerDatabase.Migrate(cs);
    var after = SqlServerDatabase.Check(cs);
    if (after.Status != SqlServerDatabase.Status.Ready) return Fail($"同步后状态异常：{after.Status} {after.Error}");
    Console.WriteLine(before.Status == SqlServerDatabase.Status.DatabaseMissing ? "已创建数据库和全部表。" : "已同步。");
    return 0;
}

// 显示服务器状态。false = 不能继续
static bool Describe(SqlServerDatabase.CheckResult r, string cs)
{
    switch (r.Status)
    {
        case SqlServerDatabase.Status.ConnectFailed:
            Fail("无法连接：" + r.Error);
            return false;
        case SqlServerDatabase.Status.NewerThanApp:
            Fail("服务器上有当前代码里没有的迁移（可能由更新的分支同步过）。请先更新代码。");
            return false;
        case SqlServerDatabase.Status.DatabaseMissing:
            Console.WriteLine("数据库还不存在（update 时自动创建）。");
            return true;
        case SqlServerDatabase.Status.NeedsUpgrade:
            using (var ctx = new JwDataContext(DbContextFactoryBuilder.BuildOptions(DbProviders.SqlServer, cs)))
                foreach (var m in ctx.Database.GetPendingMigrations()) Console.WriteLine("  待执行：" + m);
            return true;
        default:
            Console.WriteLine("表结构已是最新。");
            return true;
    }
}

// 待执行的迁移里会丢数据的操作（手写 SQL 的内容无法判断，只提示）
static List<string> Drops(JwDataContext ctx)
{
    var assembly = ctx.GetService<IMigrationsAssembly>();
    var found = new List<string>();
    foreach (var id in ctx.Database.GetPendingMigrations())
        foreach (var op in assembly.CreateMigration(assembly.Migrations[id], ctx.Database.ProviderName!).UpOperations)
        {
            if (op is DropColumnOperation c) found.Add($"{id}：删除列 {c.Table}.{c.Name}");
            else if (op is DropTableOperation t) found.Add($"{id}：删除表 {t.Name}");
            else if (op is SqlOperation) Console.WriteLine($"  注意：{id} 含手写 SQL，请自行确认内容。");
        }
    return found;
}

// 比较实体类和迁移时不连接数据库，所以这里的连接字符串只是占位
static (string Label, string Project, DbContextOptions<JwDataContext> Options)[] Providers() =>
[
    ("SQL Server", "JwData.Migrations.SqlServer", DbContextFactoryBuilder.BuildOptions(DbProviders.SqlServer, "Server=.;Database=design")),
    ("SQLite", "JwData", DbContextFactoryBuilder.BuildOptions(DbProviders.Sqlite, "Data Source=:memory:")),
];

static string? Connection()
{
    var cs = Environment.GetEnvironmentVariable(ConnectionVariable);
    if (string.IsNullOrWhiteSpace(cs)) return null;
    if (new SqlConnectionStringBuilder(cs).InitialCatalog.Length == 0) throw new InvalidOperationException("连接字符串里没有指定 Database。");
    return cs;
}

// 显示用（不含用户名和密码）
static string Target(string cs)
{
    var b = new SqlConnectionStringBuilder(cs);
    return $"{b.DataSource} / {b.InitialCatalog}";
}

static string RepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        if (Directory.Exists(Path.Combine(dir.FullName, "JwData.Migrations.SqlServer")) && Directory.Exists(Path.Combine(dir.FullName, "JwData")))
            return dir.FullName;
    throw new InvalidOperationException("找不到仓库根目录。");
}
