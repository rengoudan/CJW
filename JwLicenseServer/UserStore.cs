using JwCore;
using Microsoft.Data.SqlClient;

namespace JwLicenseServer;

public sealed record UserRow(long Id, string Account, string DisplayName, bool IsEnabled, string CreatedAt, string LastLoginAt);
public sealed record UserCreate(string? Account, string? DisplayName, string? Password);
public sealed record UserUpdate(string? DisplayName, bool IsEnabled);
public sealed record UserPassword(string? Password);

/// <summary>
/// 2026年12月24日 软件用户（客户端连接 SQL Server 时的登录账号）。
/// 数据在业务用的 SQL Server 的 JwUserDatas 表，客户端登录时直接比对这张表，不经过本服务。
/// 表由 Tools/JwDbMigrate（或新版客户端启动时）创建，这里不建表。表结构：JwCore/JwUserData.cs。
/// </summary>
public sealed class UserStore
{
    private readonly string _connectionString = "";
    private readonly string? _configError;

    public UserStore(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            _configError = "没有配置 SQL Server 连接。请在 appsettings.Production.json 里填写 SqlServer:ConnectionString，然后重启服务。";
            return;
        }
        try
        {
            // 默认情况下连接失败会被连接池缓存最长 1 分钟；建库、恢复网络后要能马上连上
            var b = new SqlConnectionStringBuilder(connectionString) { PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock };
            if (b.InitialCatalog.Length == 0) throw new ArgumentException("没有指定 Database");
            _connectionString = b.ConnectionString;
            Target = $"{b.DataSource} / {b.InitialCatalog}";
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or KeyNotFoundException)
        {
            _configError = "SqlServer:ConnectionString 格式不正确：" + ex.Message;
        }
    }

    /// <summary>显示用的连接目标（不含账号和密码）。</summary>
    public string Target { get; } = "";

    public (List<UserRow> Users, string? Error) List()
    {
        var list = new List<UserRow>();
        string? error = Run(c =>
        {
            using var cmd = Cmd(c, "SELECT Id, Account, DisplayName, IsEnabled, CreationTime, LastLoginTime FROM dbo.JwUserDatas ORDER BY Account");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new UserRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetBoolean(3),
                    r.GetDateTime(4).ToString("s"), r.IsDBNull(5) ? "" : r.GetDateTime(5).ToString("s")));
            return null;
        });
        return (list, error);
    }

    public string? Create(string? account, string? displayName, string? password)
    {
        account = (account ?? "").Trim();
        displayName = (displayName ?? "").Trim();
        if (account.Length is 0 or > 50 || account.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch))) return "账号不能为空或包含空格，且不超过 50 字";
        if (displayName.Length > 50) return "姓名不超过 50 字";
        if (CheckPassword(password) is { } invalid) return invalid;
        return Run(c =>
        {
            using var cmd = Cmd(c, @"INSERT INTO dbo.JwUserDatas(Account, DisplayName, PasswordHash, IsEnabled, CreationTime)
                VALUES(@a, @n, @p, 1, SYSDATETIME())", ("@a", account), ("@n", displayName), ("@p", PasswordHasher.Hash(password!)));
            cmd.ExecuteNonQuery();
            return null;
        });
    }

    public (string Account, string? Error) Update(long id, string? displayName, bool isEnabled)
    {
        displayName = (displayName ?? "").Trim();
        if (displayName.Length > 50) return ("", "姓名不超过 50 字");
        return Change("UPDATE dbo.JwUserDatas SET DisplayName = @n, IsEnabled = @e OUTPUT inserted.Account WHERE Id = @id",
            ("@n", displayName), ("@e", isEnabled), ("@id", id));
    }

    public (string Account, string? Error) ResetPassword(long id, string? password) =>
        CheckPassword(password) is { } invalid
            ? ("", invalid)
            : Change("UPDATE dbo.JwUserDatas SET PasswordHash = @p OUTPUT inserted.Account WHERE Id = @id", ("@p", PasswordHasher.Hash(password!)), ("@id", id));

    public (string Account, string? Error) Delete(long id) =>
        Change("DELETE FROM dbo.JwUserDatas OUTPUT deleted.Account WHERE Id = @id", ("@id", id));

    private static string? CheckPassword(string? password) =>
        password is null || password.Length is < 8 or > 100 ? "密码应为 8〜100 个字符" : null;

    private (string Account, string? Error) Change(string sql, params (string Name, object Value)[] args)
    {
        string account = "";
        string? error = Run(c =>
        {
            using var cmd = Cmd(c, sql, args);
            if (cmd.ExecuteScalar() is not string a) return "用户不存在";
            account = a;
            return null;
        });
        return (account, error);
    }

    private string? Run(Func<SqlConnection, string?> work)
    {
        if (_configError != null) return _configError;
        try
        {
            using var c = new SqlConnection(_connectionString);
            c.Open();
            return work(c);
        }
        catch (SqlException ex)
        {
            return ex.Number switch
            {
                2601 or 2627 => "已有相同的账号",
                4060 => $"无法打开数据库（{Target}）。数据库不存在，或 SQL Server 账号没有访问权限。没有创建时，请先在开发机上运行 Tools/JwDbMigrate 的 update。",
                208 => "数据库里还没有用户表（JwUserDatas）。请先在开发机上运行 Tools/JwDbMigrate 的 update。",
                229 or 230 => "SQL Server 账号没有访问用户表（JwUserDatas）的权限。",
                _ => "SQL Server 操作失败：" + ex.Message,
            };
        }
        catch (InvalidOperationException ex)
        {
            return "无法连接 SQL Server：" + ex.Message;
        }
    }

    private static SqlCommand Cmd(SqlConnection c, string sql, params (string Name, object Value)[] args)
    {
        var cmd = new SqlCommand(sql, c);
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }
}
