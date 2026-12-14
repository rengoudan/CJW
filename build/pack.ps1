<#
2026年12月13日 RGBJW 打包（Velopack）并上传到 JwLicenseServer。

步骤：
  1. 读取 Directory.Build.props 里的版本号（发布新版本时只改那里）
  2. dotnet publish RGBJWMain（x64，自包含：.NET 10 运行时一起打进包里，目标电脑不需要另装 .NET）
  3. 从服务器下载上一个版本的 full 包，用来生成差量（delta）更新包
  4. vpk pack → build\out\releases\ 下生成 *-full.nupkg、*-delta.nupkg、*-Setup.exe、*-Portable.zip
  5. 上传到服务器（作为「草稿」），再到管理页面「版本管理」发布

用法（PowerShell）：
  $env:RGBJW_UPLOAD_TOKEN = '<服务器 Upload:Token 的值>'
  .\build\pack.ps1 -Notes '不具合の修正'
  .\build\pack.ps1 -NoUpload                         # 只打包不上传
  .\build\pack.ps1 -NoDelta                          # 不生成差量包，只生成 full 包
  .\build\pack.ps1 -ServerUrl http://localhost:5000  # 换服务器（默认与 JwLicense/LicenseDefaults.cs 相同）

上传令牌不要写进脚本或提交到版本库，用环境变量 RGBJW_UPLOAD_TOKEN 或 -UploadToken 传入。
#>
param(
    [string]$ServerUrl = $(if ($env:RGBJW_SERVER_URL) { $env:RGBJW_SERVER_URL } else { 'https://www.rgballwin.com:44309' }),
    [string]$UploadToken = 'uk7ynbsbstXr5Vmz4OSrhXKyIi8zgHJrbIREJIXz4ps',
    [string]$Notes = '',
    [switch]$NoUpload,
    # 不下载上一个版本，只生成 full 包（不生成差量）
    [switch]$NoDelta,
    # 包名决定安装位置 %LocalAppData%\<PackId>。不要用 RGBJW：那是用户数据文件夹（数据库・许可证・日志），卸载时会被整个删除。
    # 发布过一次以后不能再改，否则客户端会当成另一个程序。
    [string]$PackId = 'RGBJWCAD',
    # 显示名称：桌面・开始菜单快捷方式的名字，也是「应用和功能」里显示的名字
    [string]$PackTitle = 'JW設計図の自動認識-予算を自動生成',
    [string]$PackAuthors = 'R.G.B',
    # 安装程序（Setup.exe）的图标。程序 exe 本身的图标在 RGBJWMain.csproj 的 ApplicationIcon 里设置。
    [string]$Icon = '',
    # 只在测试时使用：覆盖 Directory.Build.props 的版本号
    [string]$Version = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $PSScriptRoot 'out'
$publishDir = Join-Path $out 'publish'
$releaseDir = Join-Path $out 'releases'
$ServerUrl = $ServerUrl.TrimEnd('/')
if (-not $Icon) { $Icon = Join-Path $root 'RGBJWMain\app.ico' }

function Invoke-Native([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe 失败（退出码 $LASTEXITCODE）：$($arguments -join ' ')" }
}

# 清空文件夹里的内容（文件夹本身保留：资源管理器或终端停在里面时也能清）
function Clear-Folder([string]$dir) {
    New-Item -ItemType Directory -Force $dir | Out-Null
    Get-ChildItem -Force $dir | Remove-Item -Recurse -Force
}

# 1. 版本号
if (-not $Version) {
    [xml]$props = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'Directory.Build.props')
    $Version = ($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "版本号必须是 x.y.z：'$Version'" }
Write-Host "== RGBJW $Version ($PackId)" -ForegroundColor Cyan

# 2. 发布
Push-Location $root
try {
    Invoke-Native dotnet @('tool', 'restore')
    Clear-Folder $publishDir
    Invoke-Native dotnet @('publish', 'RGBJWMain\RGBJWMain.csproj', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        "-p:Version=$Version", '-o', $publishDir)
    # 2026年12月14日 安装包里不能带数据库和用户设置：首次启动时程序会在 %LocalAppData%\RGBJW 自动建空库。
    # 如果包里带了，AppDataPaths.MigrateLegacyData 会把它当成旧版数据复制过去（开发机的数据就进了客户电脑）。
    $userData = Get-ChildItem -Recurse -File $publishDir -Include '*.db', '*.db-wal', '*.db-shm', '*.sqlite', 'appconfig.json'
    if ($userData) { throw "发布目录里有数据库/用户设置文件，不能打包：`n  $($userData.FullName -join "`n  ")" }

    # 3. 上一个版本（用于差量）。服务器上还没有版本、或连不上时，只生成 full 包。
    Clear-Folder $releaseDir
    if ($NoDelta) {
        Write-Host '-NoDelta：不生成差量包，只生成 full 包。'
    } else {
        & dotnet vpk download http --url "$ServerUrl/updates/channel/beta" -o $releaseDir
        if ($LASTEXITCODE -ne 0) { Write-Warning '没有取到上一个版本，只生成 full 包（客户端会下载完整包）。' }
    }

    # 4. 打包
    $packArgs = @('vpk', 'pack', '-u', $PackId, '-v', $Version, '-p', $publishDir, '-e', 'RGBJWMain.exe', '-o', $releaseDir,
        '-r', 'win-x64', '--packTitle', $PackTitle, '--packAuthors', $PackAuthors)
    if ($Icon) { $packArgs += @('--icon', $Icon) }
    Invoke-Native dotnet $packArgs
}
finally {
    Pop-Location
}

$files = @(
    "$PackId-$Version-full.nupkg",
    "$PackId-$Version-delta.nupkg",
    "$PackId-win-Setup.exe",
    "$PackId-win-Portable.zip"
) | ForEach-Object { Join-Path $releaseDir $_ } | Where-Object { Test-Path $_ }
Write-Host "生成的文件：" -ForegroundColor Cyan
$files | ForEach-Object { Write-Host ("  {0}  {1:N1} MB" -f (Split-Path -Leaf $_), ((Get-Item $_).Length / 1MB)) }

# 5. 上传
if ($NoUpload) { Write-Host '未上传（-NoUpload）。可以在管理页面「版本管理」里手动上传上面的文件。'; return }
if (-not $UploadToken) { throw '没有上传令牌：请设置环境变量 RGBJW_UPLOAD_TOKEN（= 服务器的 Upload:Token），或加 -NoUpload' }

# 更新说明经文件传给 curl（避免命令行编码把日文弄乱）
$notesFile = Join-Path $out 'notes.txt'
[IO.File]::WriteAllText($notesFile, $Notes, (New-Object Text.UTF8Encoding($false)))
$curlArgs = @('-sS', '--fail-with-body', '-X', 'POST', "$ServerUrl/api/releases/upload",
    '-H', "Authorization: Bearer $UploadToken", '-F', "notes=<$notesFile")
foreach ($f in $files) { $curlArgs += @('-F', "files=@$f") }
Write-Host "上传到 $ServerUrl ..." -ForegroundColor Cyan
$response = & curl.exe @curlArgs
if ($LASTEXITCODE -ne 0) { throw "上传失败：$response" }
Write-Host $response
Write-Host "已上传为草稿。请到 $ServerUrl/admin/ 「版本管理」确认后发布。" -ForegroundColor Green
