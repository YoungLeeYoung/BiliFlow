#requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^v(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]{0,3})(-(alpha|beta|rc)\.(0|[1-9][0-9]*))?\z', Options = 'None')]
    [string]$Tag,
    [switch]$Installer
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$version = $Tag.Substring(1)
$name = "BiliFlow-$Tag-win-x64"
$destination = Join-Path $root 'artifacts/release'
$stage = Join-Path $root "artifacts/pack-$([guid]::NewGuid().ToString('N'))"
$app = Join-Path $stage $name
$sdk = Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet/dotnet.exe'
if ($env:GITHUB_ACTIONS -or !(Test-Path -LiteralPath $sdk)) { $sdk = 'dotnet' }

Push-Location $root
try {
    & $sdk publish src/BiliFlow.App/BiliFlow.App.csproj -c Release -r win-x64 --self-contained true `
        "-p:Version=$version" -p:DebugType=None -p:DebugSymbols=false `
        --artifacts-path "$stage/build" -o $app
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

    $product = (Get-Item -LiteralPath "$app/BiliFlow.App.exe").VersionInfo.ProductVersion
    if ($product.Split('+')[0] -cne $version) { throw "Unexpected version: $product" }
    $instructions = if ($Installer) { "**推荐安装版** · $name-Setup.exe — 双击安装，自动添加开始菜单入口。" } else { '' }
    $notes = @"
## BiliFlow $Tag · Windows x64

$instructions

**免安装版** · $name-Portable.zip — 完整解压后运行 BiliFlow.App.exe，保留整个文件夹。

两种版本任选其一，均包含 .NET 运行时，共用当前用户的设置和历史。无需下载 .sha256 校验文件或 Source code 源码包。
首次启动会从 GitHub 自动获取缺失的 [yt-dlp](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.10.26)、[FFmpeg 和 ffprobe](https://github.com/GyanD/codexffmpeg/releases/tag/9.0.2)，并校验 SHA-256。无需手动安装。请保持联网，等待左下角显示“组件正常”。如连接中断，请在设置中点击“修复缺失组件”。
支持启动时检查软件和组件更新。软件更新下载后，请在设置中选择“退出并更新软件”。旧版需手动升级一次。
如有未完成的任务，重启后可在下载管理中继续。

此版本未签名。请仅下载有权保存的内容。
"@
    Set-Content -LiteralPath "$app/README.txt" -Value $notes -Encoding utf8BOM
    $zip = "$stage/$name-Portable.zip"
    $archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        foreach ($file in Get-ChildItem -LiteralPath $app -Recurse -File) {
            if ($file.Extension -eq '.pdb') { continue }
            if ($file.Extension -ne '.dll' -and $file.Name -notin @(
                'BiliFlow.App.exe', 'createdump.exe', 'BiliFlow.App.deps.json', 'BiliFlow.App.runtimeconfig.json', 'README.txt'
            )) { throw "Unexpected file: $($file.Name)" }
            $path = [IO.Path]::GetRelativePath($stage, $file.FullName).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $path, 'Fastest')
        }
    } finally { $archive.Dispose() }

    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($file in 'BiliFlow.App.exe','BiliFlow.App.dll','coreclr.dll','hostfxr.dll','e_sqlite3.dll','README.txt','BiliFlow.App.deps.json','BiliFlow.App.runtimeconfig.json') {
            $entry = $archive.GetEntry("$name/$file")
            if (!$entry -or !$entry.Length) { throw "Missing file: $file" }
        }
    } finally { $archive.Dispose() }

    [void][IO.Directory]::CreateDirectory($destination)
    if ($Installer) {
        $compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
        if (!(Test-Path -LiteralPath $compiler)) { $compiler = 'ISCC.exe' }
        $setup = "$name-Setup.exe"
        & $compiler /Qp "/DProductVersion=$version" "/DPublishDir=$app" "/O$stage" "/F$name-Setup" "$PSScriptRoot/BiliFlow.iss"
        if ($LASTEXITCODE -ne 0) { throw "Installer build failed ($LASTEXITCODE)" }
        $setupHash = (Get-FileHash -LiteralPath "$stage/$setup" -Algorithm SHA256).Hash.ToLowerInvariant()
        Move-Item -LiteralPath "$stage/$setup" -Destination "$destination/$setup" -Force
        Set-Content -LiteralPath "$destination/$setup.sha256" -Value "$setupHash  $setup" -Encoding ascii -NoNewline
    }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    Move-Item -LiteralPath $zip -Destination "$destination/$name-Portable.zip" -Force
    Set-Content -LiteralPath "$destination/$name-Portable.zip.sha256" -Value "$hash  $name-Portable.zip" -Encoding ascii -NoNewline
    Set-Content -LiteralPath "$destination/ReleaseNotes.md" -Value $notes -Encoding utf8
    Write-Host "$destination/$name-Portable.zip ($hash)"
} finally {
    Pop-Location
    if ((Split-Path -Parent $stage) -eq (Join-Path $root 'artifacts') -and
        (Split-Path -Leaf $stage) -match '^pack-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $stage)) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
