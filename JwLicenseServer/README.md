# JwLicenseServer — RGBJW 授权服务端

客户端启动时把机器码发到这里。没见过的机器自动登记并默认允许；管理页面可以随时吊销、恢复、调整级别。

## 运行

需要 .NET 10 运行时（ASP.NET Core）。

```powershell
dotnet publish JwLicenseServer -c Release -o publish
```

把 `publish` 目录放到服务器上，运行 `JwLicenseServer.exe`（或 `dotnet JwLicenseServer.dll`）。
建议放在 IIS / Nginx 等反向代理后面，由代理提供 HTTPS。

管理页面：`https://<地址>/admin/`

## 配置（appsettings.json 或环境变量）

| 配置 | 环境变量 | 说明 |
|---|---|---|
| `DataDir` | `DataDir` | 数据目录，默认 `App_Data`。里面有数据库、签名私钥、登录密钥 |
| `Admin:Password` | `Admin__Password` | 管理员密码。不设置时首次启动会生成随机密码，写在 `DataDir/admin-password.txt` |
| `PathBase` | `PathBase` | 部署在子路径时填写，例如 `/jwlicense` |
| `TrustProxy` | `TrustProxy` | 在反向代理后面时设为 `true`，否则记录到的 IP 都是代理的地址 |

## 必须和客户端对应的两项

在 `JwLicense/LicenseDefaults.cs`：

1. `ServerUrl`：本服务的公开地址（客户端会访问 `<ServerUrl>/api/checkin`）。
2. `PublicKey`：管理页面「设置」里显示的公钥。它和 `DataDir/signing-key.pem` 成对。

## 需要保管好的文件

- `DataDir/signing-key.pem`：签名私钥。**泄露后任何人都能伪造「允许」；丢失或更换后，已发布的客户端全部无法通过校验**，只能改公钥重新发布客户端。请备份，不要提交到版本库。
- `DataDir/license.db`：设备、级别、设置、操作记录。

## 验证

`Tools/JwLicenseCheck` 会对一个运行中的服务端把客户端的各种情况跑一遍（新设备、断网、过期、改系统时间、伪造应答、吊销、调级、待审核）。
它会改写设置和设备，请只对测试用的数据目录运行，用法见该项目 `Program.cs` 开头。
