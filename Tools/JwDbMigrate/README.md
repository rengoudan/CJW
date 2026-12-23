# JwDbMigrate（开发用）

把实体类（`JwCore`）的表结构同步到 SQL Server，数据库不存在时自动创建。
只处理表结构，不搬业务数据。核心软件不引用这个项目，也不随产品发布。

## 准备

连接字符串用环境变量指定（含密码，不要提交到版本库）：

```powershell
$env:JW_SQLSERVER_CONNECTION = 'Server=192.168.1.10;Database=JwData;User ID=...;Password=...;TrustServerCertificate=True'
```

`add` 需要 dotnet-ef：`dotnet tool install -g dotnet-ef`

## 用法（仓库根目录）

```powershell
dotnet run --project Tools/JwDbMigrate -- status          # 查看状态（只读）
dotnet run --project Tools/JwDbMigrate -- add beam-addxxx # 实体类改动后：生成 SQL Server／SQLite 两份迁移
dotnet run --project Tools/JwDbMigrate -- update          # 建库・更新表（执行前会询问）
```

- 实体类没有改动、只想在新服务器上建库：直接 `update`。
- `add` 生成的迁移在 `JwData.Migrations.SqlServer/Migrations` 和 `JwData/Migrations`，检查后和实体类一起提交。
- 改列名会被生成为「删除旧列＋新增列」，旧数据会丢失。请手动改成 `RenameColumn`。
- 待执行的迁移会删除列或表时 `update` 会停止，确认无误后加 `--allow-drop`。
- `--yes` 不询问直接执行。
