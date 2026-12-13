<#
2026年12月13日 JwLicenseServer 发布包（直接运行 exe，HTTPS 44309，手动上传到服务器）。

生成：build\out\JwLicenseServer-<版本>.zip
  ・不包含 appsettings.Production.json（服务器专用配置：证书、密码、令牌、数据目录）——覆盖升级时不会冲掉
  ・不包含 App_Data（数据库、签名私钥、安装包）
  ・附带 appsettings.Production.example.json（第一次部署时复制改名后填写）
  ・附带 install-service.ps1（用 NSSM 注册为 Windows 服务）

用法：
  .\build\publish-server.ps1                 # 依赖框架：服务器需装 ASP.NET Core 10 运行时
  .\build\publish-server.ps1 -SelfContained  # 自带运行时：服务器不用装 .NET，包大约 +40MB

服务器上的部署步骤见 JwLicenseServer\README.md「正式服务器部署」。
#>
param(
    [switch]$SelfContained,
    # 只在测试时使用：覆盖 Directory.Build.props 的版本号
    [string]$Version = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $PSScriptRoot 'out'
$stage = Join-Path $out 'server\JwLicenseServer'

function Invoke-Native([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe 失败（退出码 $LASTEXITCODE）：$($arguments -join ' ')" }
}

if (-not $Version) {
    [xml]$props = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'Directory.Build.props')
    $Version = ($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
}
Write-Host "== JwLicenseServer $Version $(if ($SelfContained) { '(自带运行时)' } else { '(依赖框架)' })" -ForegroundColor Cyan

New-Item -ItemType Directory -Force $stage | Out-Null
Get-ChildItem -Force $stage | Remove-Item -Recurse -Force

Invoke-Native dotnet @('publish', (Join-Path $root 'JwLicenseServer\JwLicenseServer.csproj'), '-c', 'Release', '-r', 'win-x64',
    '--self-contained', $(if ($SelfContained) { 'true' } else { 'false' }), "-p:Version=$Version", '-o', $stage)

# 不能进发布包的东西
foreach ($name in @('App_Data', 'appsettings.Development.json', 'appsettings.Production.json', 'web.config')) {
    $p = Join-Path $stage $name
    if (Test-Path $p) { Remove-Item -Recurse -Force $p; Write-Host "  已排除 $name" }
}
Copy-Item (Join-Path $PSScriptRoot 'server\appsettings.Production.example.json') $stage
Copy-Item (Join-Path $PSScriptRoot 'server\install-service.ps1') $stage

$zip = Join-Path $out "JwLicenseServer-$Version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
# 逐个文件写入，路径用「/」。Compress-Archive／ZipFile 在 PowerShell 5.1 里写的是反斜杠，
# 有的解压工具会解成「wwwroot\admin.html」这样的文件名。
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
try {
    $prefix = (Resolve-Path $stage).Path.TrimEnd('\') + '\'
    foreach ($file in Get-ChildItem -Recurse -File $stage) {
        $entry = $file.FullName.Substring($prefix.Length).Replace('\', '/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $archive.Dispose()
}
Write-Host ("生成：{0}  {1:N1} MB" -f $zip, ((Get-Item $zip).Length / 1MB)) -ForegroundColor Green
Write-Host @"

服务器上：
  第一次：解压到程序目录 → 复制 appsettings.Production.example.json 为 appsettings.Production.json 并填写
          → 管理员 PowerShell 运行 .\install-service.ps1（NSSM 注册服务并启动）
  升级：  nssm stop JwLicenseServer → 解压覆盖（appsettings.Production.json 和数据目录不会被覆盖）→ nssm start JwLicenseServer
  确认：  https://<地址>:44309/admin/
"@
