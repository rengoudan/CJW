<#
2026年12月13日 用 NSSM 把 JwLicenseServer.exe 注册为 Windows 服务（在服务器上，以管理员身份运行）。

放在 JwLicenseServer.exe 旁边运行（发布 zip 里已经带着）：
  .\install-service.ps1                                   # 安装（已安装时更新设置）并启动
  .\install-service.ps1 -Nssm C:\tools\nssm\win64\nssm.exe  # nssm 不在 PATH 里时指定路径
  .\install-service.ps1 -Uninstall                        # 停止并删除服务（不动程序和数据）

做的事：
  ・服务名 JwLicenseServer，开机自动启动，工作目录 = 本脚本所在的程序目录
  ・程序输出写到 logs\service.log（超过 10MB 自动换新文件）
  ・程序意外退出 5 秒后自动重启
  ・Windows 防火墙放开入站 TCP 44309（-Port 可改，-NoFirewall 跳过）

运行前请先准备好 appsettings.Production.json（证书、数据目录、密码、令牌），见 appsettings.Production.example.json。
#>
param(
    [string]$Nssm = '',
    [string]$ServiceName = 'JwLicenseServer',
    [int]$Port = 44309,
    [switch]$NoFirewall,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$app = $PSScriptRoot
$exe = Join-Path $app 'JwLicenseServer.exe'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw '请用「以管理员身份运行」打开 PowerShell 后再执行本脚本。'
}

# nssm 的位置：-Nssm 参数 → 本目录 → PATH
if (-not $Nssm) {
    foreach ($candidate in @((Join-Path $app 'nssm.exe'), (Join-Path $app 'nssm\win64\nssm.exe'))) {
        if (Test-Path $candidate) { $Nssm = $candidate; break }
    }
}
if (-not $Nssm) {
    $cmd = Get-Command nssm.exe -ErrorAction SilentlyContinue
    if ($cmd) { $Nssm = $cmd.Source }
}
if (-not $Nssm -or -not (Test-Path $Nssm)) {
    throw '找不到 nssm.exe：请用 -Nssm 指定路径，或把 nssm.exe（64 位版）放在本脚本旁边。'
}

function Invoke-Nssm {
    # nssm 的输出是 UTF-16，直接显示会乱码，这里只看退出码
    & $Nssm @args | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "nssm $($args -join ' ') 失败（退出码 $LASTEXITCODE）" }
}

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue

if ($Uninstall) {
    if (-not $existing) { Write-Host "服务 $ServiceName 不存在。"; return }
    if ($existing.Status -ne 'Stopped') { Invoke-Nssm stop $ServiceName }
    Invoke-Nssm remove $ServiceName confirm
    Write-Host "已删除服务 $ServiceName（程序文件、数据目录、防火墙规则保留）。" -ForegroundColor Green
    return
}

if (-not (Test-Path $exe)) { throw "找不到 $exe：请把本脚本放在 JwLicenseServer.exe 旁边运行。" }
if (-not (Test-Path (Join-Path $app 'appsettings.Production.json'))) {
    throw '还没有 appsettings.Production.json：请先把 appsettings.Production.example.json 复制改名并填写（证书、数据目录等）。'
}

if ($existing) {
    Write-Host "服务 $ServiceName 已存在，更新设置。"
    if ($existing.Status -ne 'Stopped') { Invoke-Nssm stop $ServiceName }
    Invoke-Nssm set $ServiceName Application $exe
}
else {
    Invoke-Nssm install $ServiceName $exe
}

# 工作目录必须是程序目录：服务端从这里读 appsettings*.json 和 wwwroot\admin.html
Invoke-Nssm set $ServiceName AppDirectory $app
Invoke-Nssm set $ServiceName DisplayName 'RGBJW License Server'
Invoke-Nssm set $ServiceName Description "RGBJW 授权・自动更新服务（HTTPS $Port）"
Invoke-Nssm set $ServiceName Start SERVICE_AUTO_START

$logs = Join-Path $app 'logs'
New-Item -ItemType Directory -Force $logs | Out-Null
Invoke-Nssm set $ServiceName AppStdout (Join-Path $logs 'service.log')
Invoke-Nssm set $ServiceName AppStderr (Join-Path $logs 'service.log')
Invoke-Nssm set $ServiceName AppRotateFiles 1
Invoke-Nssm set $ServiceName AppRotateOnline 1
Invoke-Nssm set $ServiceName AppRotateBytes 10485760

Invoke-Nssm set $ServiceName AppExit Default Restart
Invoke-Nssm set $ServiceName AppRestartDelay 5000
# 停止时先发 Ctrl+C，给程序 15 秒处理完正在进行的请求
Invoke-Nssm set $ServiceName AppStopMethodConsole 15000

if (-not $NoFirewall) {
    $ruleName = "JwLicenseServer HTTPS $Port"
    if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow | Out-Null
        Write-Host "已添加防火墙规则：$ruleName"
    }
}

# 启动失败时不中断，下面显示日志方便查原因（证书、端口占用等）
& $Nssm start $ServiceName | Out-Null
Start-Sleep -Seconds 3
$svc = Get-Service -Name $ServiceName
Write-Host "服务 $ServiceName：$($svc.Status)" -ForegroundColor $(if ($svc.Status -eq 'Running') { 'Green' } else { 'Yellow' })
$log = Join-Path $logs 'service.log'
if (Test-Path $log) { Get-Content $log -Tail 10 -Encoding UTF8 }
Write-Host @"

确认：浏览器打开 https://<地址>:$Port/admin/
升级：nssm stop $ServiceName → 解压新 zip 覆盖本目录 → nssm start $ServiceName
"@
