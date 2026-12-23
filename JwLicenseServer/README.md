# JwLicenseServer — RGBJW 授权服务端

客户端启动时把机器码发到这里。没见过的机器自动登记并默认允许；管理页面可以随时吊销、恢复、调整级别。

## 运行

需要 .NET 10 运行时（ASP.NET Core）。用 `-SelfContained` 打包则不需要。

## 正式服务器部署（直接运行 exe，HTTPS 44309，2026-12-13）

在开发机上生成发布包：

```powershell
.\build\publish-server.ps1          # → build\out\JwLicenseServer-<版本>.zip
```

发布包里**没有** `appsettings.Production.json`（服务器专用配置）和 `App_Data`（数据），所以解压覆盖不会冲掉它们。

**第一次部署**

1. 把 zip 解压到程序目录，例如 `D:\JwLicenseServer`。
2. 把 `appsettings.Production.example.json` 复制为 `appsettings.Production.json`，填写：
   - `DataDir`：数据目录，建议放在程序目录之外，例如 `D:\JwLicenseData`。已经在运行的服务器，要把原来程序目录下的 `App_Data` 整个移过去（或者这里直接填原来 `App_Data` 的路径）。
   - `Kestrel:Endpoints:Https`：端口 44309 和证书（pfx 文件，或 Windows 证书存储里的证书）。
   - `Admin:Password`、`Upload:Token`、`PathBase`。
3. 准备 [NSSM](https://nssm.cc/)（64 位版 `nssm.exe`，放进 PATH，或放在程序目录里）。
4. 以管理员身份打开 PowerShell，在程序目录运行（注册服务「JwLicenseServer」：开机自启、意外退出自动重启、
   日志写到 `logs\service.log`、防火墙放开 TCP 44309，然后启动）：

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install-service.ps1
   ```

   `-Nssm <路径>` 指定 nssm 位置；`-Uninstall` 删除服务（程序和数据不动）。
   用 `-ExecutionPolicy Bypass` 是因为从网上下载的 zip 解压出来的脚本会被默认策略拦住。
5. 用浏览器打开 `https://<地址>:44309/admin/` 确认。启动失败时看 `logs\service.log`（常见原因：证书路径或密码不对、端口被占用）。

**以后升级**：

```powershell
nssm stop JwLicenseServer
# 把新的 zip 解压覆盖到程序目录（appsettings.Production.json 和数据目录不会被覆盖）
nssm start JwLicenseServer
```

改了 `appsettings.Production.json`（换证书、令牌等）后执行 `nssm restart JwLicenseServer` 才生效。

客户端 `JwLicense/LicenseDefaults.cs` 的 `ServerUrl` 必须和实际地址一致（主机名、`:44309`、以及 `PathBase` 子路径）。

管理页面：`https://<地址>:44309/admin/`

## 配置（appsettings.json 或环境变量）

| 配置 | 环境变量 | 说明 |
|---|---|---|
| `DataDir` | `DataDir` | 数据目录，默认 `App_Data`。里面有数据库、签名私钥、登录密钥 |
| `Admin:Password` | `Admin__Password` | 管理员密码。不设置时首次启动会生成随机密码，写在 `DataDir/admin-password.txt` |
| `PathBase` | `PathBase` | 部署在子路径时填写，例如 `/jwlicense` |
| `TrustProxy` | `TrustProxy` | 在反向代理后面时设为 `true`，否则记录到的 IP 都是代理的地址 |
| `Upload:Token` | `Upload__Token` | 打包脚本 `build/pack.ps1` 上传安装包用的令牌。不设置时脚本上传关闭（管理页面仍可手动上传） |
| `Upload:MaxMB` | `Upload__MaxMB` | 单次上传上限，默认 1024 MB |
| `SqlServer:ConnectionString` | `SqlServer__ConnectionString` | 软件用户所在的业务用 SQL Server（管理页面「用户」）。不设置时用户页不可用，其他功能照常 |
| `Snapshot:MaxMB` | `Snapshot__MaxMB` | 单份业务数据快照的上限，默认 1024 MB |

## 安装包与自动更新（2026-12-13）

客户端（RGBJWMain）用 Velopack 安装到 `%LocalAppData%\RGBJWCAD`，启动时向本服务检查更新。

- 发布流程：改 `Directory.Build.props` 的版本号 → 运行 `build/pack.ps1`（自动上传为草稿）→ 管理页面「版本管理」里填更新说明、选渠道、发布。
- 渠道：`stable` 发给所有设备；`beta` 只发给在「设备」页把更新渠道设成 beta 的设备。
- 强制：已发布的强制版本中最高的那个，是客户端必须达到的最低版本，低于它的客户端不询问直接更新。
- 撤回：客户端立刻看不到；已经装上的不会回退，修复请发更高的版本号。被吊销的设备拿不到任何更新。
- 地址：客户端用 `/updates/m/<机器码>/`；最新安装程序 `/download`（可以放在网站上）；公开下载页面 `/downloads/`（日文，不需登录，根地址 `/` 也跳到这里；只列出发布到 stable 的版本，只提供安装程序和免安装 zip）；打包脚本取上一个版本用 `/updates/channel/<stable|beta>/`。
- 文件保存在 `DataDir/releases/<版本>/`，请和 `license.db` 一起备份。旧版本可以撤回后删除以节省空间。
- 放在 IIS 后面时，还要调大 `web.config` 的 `maxAllowedContentLength`（字节）；Nginx 调 `client_max_body_size`。否则大文件上传会被代理拒绝。

## 客户端异常上报（2026-12-13）

- 客户端 Error / Fatal 级别且带异常的日志（全局未处理异常和各处 `AppLog.Error`），除写本地日志外，还存到 `%LocalAppData%\RGBJW\error-outbox\`（一条一个 JSON，`JwLogging/ErrorOutbox.cs`）。
- `JwLicense/ErrorUploader.cs` 在后台上传到 `POST /api/errors`：启动 20 秒后、有新异常时、每 10 分钟、网络恢复时。断网・服务器出错时文件保留，按 1→2→5→15→30 分钟重试，下次启动也会补传。
- 客户端队列上限 500 条 / 10 MB / 30 天；同一异常 1 分钟内重复只记一条（累加次数）；路径里的用户文件夹换成 `%USERPROFILE%`。
- 服务端存在 `license.db` 的 `error_reports` 表，按「异常类型＋堆栈前 5 帧」归类。未登记的机器码也接收（授权检查关闭时设备不会登记）；按 IP 每分钟 30 次、单次 512 KB / 50 条限制。
- 管理页面「异常」：按类别查看次数・设备数・版本，明细看堆栈，标记已处理（再次发生自动变回未处理），设置保存天数（默认 90 天）。

## 在线记录与业务数据（2026-12-19）

**升级顺序**：先升级服务端，再发布客户端。旧版客户端在「设备」页显示「版本不支持」，其他功能照常。

在线记录
- 客户端（`JwLicense/DeviceAgent.cs`）在后台每 60 秒发一次心跳；3 分钟没有心跳即视为离线。连不上服务器不影响客户端使用，退出时最多等 1 秒。
- 断网期间的启动、退出、中断和异常结束先记在客户端本地，联网后补报。
- 离线原因：正常退出 / 失联（断网或关机，当时无法区分）/ 异常结束（下次启动时补报）。

业务数据
- 平时只自动上报件数汇总（顾客数、工事数等，不含名称）。完整数据只在管理员点「抓取业务数据」时上传。
- 客户端默认允许抓取，画面上没有开关，抓取时客户端也没有提示。个别设备要关闭时，把该设备 `appconfig.json` 的 `Support.AllowDataCapture` 改为 `false`，重启客户端生效。
- 数据包含顾客名、地址、电话等信息，客户在画面上无从得知，请在合同或使用条款中写明并取得同意。
- 抓取内容：整个数据库和解析・输出设定（不含数据库连接信息），可选附带原始图纸。图纸只有新版客户端导入过的才有，客户端最多保留 1 GB。使用共用 SQL Server 的设备，抓到的是整个共用库。
- 推送：只能推送到标记为「测试设备」的机器，对方确认后导入到独立的检证用数据库，原来的数据不变，可随时切回。24 小时内没有完成则失效。比客户端新的数据不能导入，要先更新客户端。
- 抓取、查看、下载、推送都写入操作记录。
- 文件在 `DataDir/snapshots/`，是未加密的客户数据，请限制该文件夹的访问权限。默认每台设备保留 5 份、30 天，在「设置」里修改；在线记录默认保留 90 天。

## 软件用户（2026-12-24）

客户端使用 SQL Server 时，启动时要登录；使用本机 SQLite 时不需要。

- 用户保存在业务用 SQL Server 的 `JwUserDatas` 表，在管理页面「用户」里新增、停用、重置密码。客户端直接比对这张表，不经过本服务，所以本服务停机不影响登录。
- 本服务所在的机器必须能连到 SQL Server。不要为此把 SQL Server 直接开放到公网。
- 建议使用单独的 SQL Server 账号，只授权用户表：`GRANT SELECT, INSERT, UPDATE, DELETE ON dbo.JwUserDatas TO <账号>;`
- 密码只保存加盐哈希，无法查看，只能重置。抓取业务数据时不包含用户表和操作记录。
- 停用、删除、重置密码在对方下次启动客户端时生效。

**首次启用的顺序**（选没有人使用的时段：建表后，旧版客户端会提示数据库版本较新，连不上 SQL Server）：

1. 升级本服务，填写 `SqlServer:ConnectionString`，重启。
2. 在开发机上运行 `Tools/JwDbMigrate` 的 `update`，创建用户表和操作记录表。
3. 在「用户」页新增用户。没有用户时，谁都无法登录。
4. 发布新版客户端，设为强制更新。各电脑第一次登录时，会先把本机数据同步到 SQL Server。

整体说明见 [需求与方案](../docs/SQLServer登录与操作记录_需求与方案.md)。

## 必须和客户端对应的两项

在 `JwLicense/LicenseDefaults.cs`：

1. `ServerUrl`：本服务的公开地址（客户端会访问 `<ServerUrl>/api/checkin`）。
2. `PublicKey`：管理页面「设置」里显示的公钥。它和 `DataDir/signing-key.pem` 成对。

## 需要保管好的文件

- `DataDir/signing-key.pem`：签名私钥。**泄露后任何人都能伪造「允许」；丢失或更换后，已发布的客户端全部无法通过校验**，只能改公钥重新发布客户端。请备份，不要提交到版本库。
- `DataDir/license.db`：设备、级别、设置、操作记录、在线记录。
- `DataDir/snapshots/`：抓取的业务数据。到期自动删除，一般不需要备份。

## 验证

`Tools/JwLicenseCheck` 会对一个运行中的服务端把客户端的各种情况跑一遍（新设备、断网、过期、改系统时间、伪造应答、吊销、调级、待审核）。
它会改写设置和设备，请只对测试用的数据目录运行，用法见该项目 `Program.cs` 开头。

`Tools/JwSupportCheck` 检查在线记录・抓取・推送（断网、续传、异常结束、SQL Server 来源等），同样只对测试用的数据目录运行。
