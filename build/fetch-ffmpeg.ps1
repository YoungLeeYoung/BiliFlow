[CmdletBinding()]
param(
    # 解压目标目录，默认仓库 tools\ffmpeg
    [string] $Destination = '',
    # 下载地址；默认 gyan.dev 的 release-essentials（含 ffmpeg.exe / ffprobe.exe）
    [string] $Url = 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip',
    # 已存在且可用时也强制重新下载
    [switch] $Force
)

$ErrorActionPreference = 'Stop'

function Write-Step([string] $message) {
    Write-Host "==> $message"
}

# 注意：不能在 param() 默认值里用 $PSScriptRoot / $PSCommandPath（参数绑定早于脚本作用域建立），
# 也不能在函数内部读 $MyInvocation.MyCommand.Path（那是函数自身的调用信息）。
function Get-RepoRoot {
    return (Split-Path -Parent (Split-Path -Parent $PSCommandPath))
}

function Get-FfmpegVersion([string] $executable) {
    try {
        $output = & $executable -version 2>&1 | Select-Object -First 1
        return $output
    }
    catch {
        return $null
    }
}

$repoRoot = Get-RepoRoot
if ([string]::IsNullOrWhiteSpace($Destination)) {
    $Destination = Join-Path $repoRoot 'tools\ffmpeg'
}

$ffmpegExe = Join-Path $Destination 'ffmpeg.exe'
$ffprobeExe = Join-Path $Destination 'ffprobe.exe'

Write-Step "目标目录：$Destination"
New-Item -ItemType Directory -Path $Destination -Force | Out-Null

if ((Test-Path $ffmpegExe) -and -not $Force) {
    $existing = Get-FfmpegVersion $ffmpegExe
    if ($existing) {
        Write-Step "已存在可用 FFmpeg，无需下载：$existing"
        Write-Host "ffmpeg.exe 路径：$ffmpegExe"
        exit 0
    }

    Write-Step '已存在的 ffmpeg.exe 无法执行，将重新下载。'
}

$workDirectory = Join-Path $Destination '.download'
New-Item -ItemType Directory -Path $workDirectory -Force | Out-Null
$archivePath = Join-Path $workDirectory 'ffmpeg-release-essentials.zip'

Write-Step "下载：$Url"
$attempt = 0
$maxAttempts = 8
$previousSize = -1

while ($true) {
    $attempt++
    if ($attempt -gt $maxAttempts) {
        throw "下载失败：已尝试 $maxAttempts 次仍未完成。"
    }

    $sizeBefore = if (Test-Path $archivePath) { (Get-Item $archivePath).Length } else { 0 }
    Write-Host "    第 $attempt 次尝试（已下载 $sizeBefore 字节）"

    # -C - 断点续传；速度过慢或长时间无进展时主动断开，交给下一轮重试
    & curl.exe -L -C - --retry 3 --retry-delay 2 --speed-limit 20000 --speed-time 60 --max-time 3600 -o $archivePath $Url
    $curlExit = $LASTEXITCODE

    $sizeAfter = if (Test-Path $archivePath) { (Get-Item $archivePath).Length } else { 0 }
    if ($curlExit -eq 0 -and $sizeAfter -gt 1MB) {
        Write-Step "下载完成：$sizeAfter 字节"
        break
    }

    if ($sizeAfter -le $sizeBefore -and $sizeAfter -eq $previousSize) {
        Write-Step '连续两次没有任何新数据，删除断点文件后重试。'
        Remove-Item -Force $archivePath -ErrorAction SilentlyContinue
        $sizeAfter = 0
    }

    $previousSize = $sizeAfter
    Write-Host "    curl 退出码 $curlExit，当前 $sizeAfter 字节，继续重试…"
    Start-Sleep -Seconds 3
}

Write-Step '解压 ffmpeg.exe 与 ffprobe.exe'
$extractDirectory = Join-Path $workDirectory 'extracted'
if (Test-Path $extractDirectory) {
    Remove-Item -Recurse -Force $extractDirectory
}

Expand-Archive -Path $archivePath -DestinationPath $extractDirectory -Force

$extractedFfmpeg = Get-ChildItem -Path $extractDirectory -Recurse -Filter 'ffmpeg.exe' | Select-Object -First 1
if (-not $extractedFfmpeg) {
    throw '压缩包内没有找到 ffmpeg.exe。'
}

Copy-Item -Force $extractedFfmpeg.FullName $ffmpegExe

$extractedFfprobe = Get-ChildItem -Path $extractDirectory -Recurse -Filter 'ffprobe.exe' | Select-Object -First 1
if ($extractedFfprobe) {
    Copy-Item -Force $extractedFfprobe.FullName $ffprobeExe
}

Remove-Item -Recurse -Force $workDirectory -ErrorAction SilentlyContinue

$version = Get-FfmpegVersion $ffmpegExe
if (-not $version) {
    throw '下载的 ffmpeg.exe 无法执行。'
}

Write-Step "完成：$version"
Write-Host "ffmpeg.exe 路径：$ffmpegExe"
