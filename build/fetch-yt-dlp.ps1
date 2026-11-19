<#
.SYNOPSIS
    下载官方 yt-dlp.exe 到仓库 tools/ 目录，并校验 SHA-256。

.DESCRIPTION
    BiliFlow 不内置 yt-dlp（避免分发第三方二进制带来的许可证与体积问题），
    因此开发机需要手动获取。本脚本从 yt-dlp 官方 GitHub Release 下载最新版：

      * 先校验本地已存在的文件：SHA-256 与官方一致就直接跳过，不重复下载；
      * 支持断点续传：网络中断后再次运行会从中断处继续；
      * 单次尝试内传输停滞会自动放弃并续传，避免长时间卡死；
      * 下载完成后对照官方 SHA2-256SUMS 校验，校验失败会删除文件并报错。

.PARAMETER Destination
    目标目录，默认是仓库根目录下的 tools。

.PARAMETER MaxAttempts
    最大续传尝试次数，默认 20。

.PARAMETER Force
    即使本地文件校验通过也重新下载。

.EXAMPLE
    pwsh -File build\fetch-yt-dlp.ps1

.EXAMPLE
    pwsh -File build\fetch-yt-dlp.ps1 -Force
#>
[CmdletBinding()]
param(
    [string] $Destination,
    [int] $MaxAttempts = 20,
    [switch] $Force
)

$ErrorActionPreference = 'Stop'

# Windows PowerShell 5.1 默认可能仍是 TLS 1.0，GitHub 需要 TLS 1.2。
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

# 注意：不能用 $PSScriptRoot 作为参数默认值——参数绑定发生在脚本作用域建立之前。
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $scriptDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
    $Destination = Join-Path $scriptDirectory '..\tools'
}

$releaseBase = 'https://github.com/yt-dlp/yt-dlp/releases/latest/download'
$destinationPath = [System.IO.Path]::GetFullPath($Destination)
New-Item -ItemType Directory -Force -Path $destinationPath | Out-Null

$executable = Join-Path $destinationPath 'yt-dlp.exe'
$checksums = Join-Path $destinationPath 'SHA2-256SUMS'

function Get-LocalHash {
    param([string] $Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

Write-Host '读取官方校验文件…'
& curl.exe -L --connect-timeout 20 --max-time 120 --no-progress-meter -o $checksums "$releaseBase/SHA2-256SUMS"
if ($LASTEXITCODE -ne 0) {
    throw '下载 SHA2-256SUMS 失败，无法校验；请检查网络后重试。'
}

$entry = Select-String -LiteralPath $checksums -Pattern '(^|\s)yt-dlp\.exe\s*$' | Select-Object -First 1
if (-not $entry) {
    throw '校验文件中没有 yt-dlp.exe 的记录。'
}

$expected = ($entry.Line -split '\s+')[0].Trim().ToLowerInvariant()

if (-not $Force) {
    $existing = Get-LocalHash -Path $executable
    if ($existing -eq $expected) {
        Write-Host "tools\yt-dlp.exe 已是最新，无需下载（SHA-256 $existing）"
        exit 0
    }

    if ($existing) {
        Write-Host "本地文件与官方校验值不一致（本地 $existing），将重新下载。"
    }
}

Write-Host "下载 yt-dlp.exe 到 $destinationPath（期望 SHA-256 $expected）"

$curlExit = 1
for ($attempt = 1; $attempt -le $MaxAttempts; $attempt++) {
    $before = if (Test-Path -LiteralPath $executable) { (Get-Item -LiteralPath $executable).Length } else { 0 }

    & curl.exe -L -C - --connect-timeout 20 --speed-limit 10000 --speed-time 60 --max-time 1800 --no-progress-meter -o $executable "$releaseBase/yt-dlp.exe"
    $curlExit = $LASTEXITCODE

    $after = if (Test-Path -LiteralPath $executable) { (Get-Item -LiteralPath $executable).Length } else { 0 }
    Write-Host ("第 {0} 次尝试：curl 退出码 {1}，当前大小 {2:N0} 字节" -f $attempt, $curlExit, $after)

    if ((Get-LocalHash -Path $executable) -eq $expected) {
        $version = & $executable --version
        Write-Host "yt-dlp.exe 校验通过（SHA-256 $expected，版本 $version）"
        exit 0
    }

    if ($curlExit -eq 0) {
        break
    }

    if ($after -le $before) {
        # 服务器不支持续传（或返回 416）时删除重来；文件已完整的情况在上面已校验退出。
        Write-Warning '本次尝试没有取得新数据，删除后重新开始。'
        Remove-Item -LiteralPath $executable -Force -ErrorAction SilentlyContinue
    }

    Start-Sleep -Seconds 3
}

$actual = Get-LocalHash -Path $executable
Remove-Item -LiteralPath $executable -Force -ErrorAction SilentlyContinue
throw "下载 yt-dlp.exe 失败（curl 退出码 $curlExit，实际 SHA-256 $actual）。请检查网络后重新运行本脚本，已下载的部分会被续传。"
