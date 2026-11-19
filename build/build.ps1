#requires -Version 5.1
<#
.SYNOPSIS
    BiliFlow 本地构建入口（Windows PowerShell 5.1 与 PowerShell 7 均可用）。

.DESCRIPTION
    统一解析 .NET SDK、设置 DOTNET_ROOT，并执行 build / test / format / run。
    之所以不让脚本直接依赖 PATH 上的 dotnet：本机同时存在多个 SDK，
    仓库通过 global.json 固定版本，脚本负责找到满足该版本的 dotnet 可执行文件。

.PARAMETER Task
    build  ：还原并构建（默认 Release）。
    test   ：构建后运行单元测试。
    format ：校验代码格式（--verify-no-changes）。
    run    ：构建并以开发模式启动应用（阻塞，关闭窗口后返回）。
    all    ：build + test + format（提交前自检，与 CI 一致）。

.PARAMETER Configuration
    构建配置，Debug 或 Release，默认 Release。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task all

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File build\build.ps1 -Task run -Configuration Debug
#>
[CmdletBinding()]
param(
    [ValidateSet('build', 'test', 'format', 'run', 'all')]
    [string]$Task = 'all',

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:RepoRoot = Split-Path -Parent $PSScriptRoot
$script:SolutionPath = Join-Path $script:RepoRoot 'BiliFlow.slnx'
$script:AppProject = Join-Path $script:RepoRoot 'src\BiliFlow.App\BiliFlow.App.csproj'

function Write-Step {
    param([string]$Message)
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Resolve-DotnetPath {
    $candidates = New-Object System.Collections.Generic.List[string]

    if ($env:DOTNET_ROOT) {
        $candidates.Add((Join-Path $env:DOTNET_ROOT 'dotnet.exe'))
    }

    # 本项目推荐的用户级 SDK 安装位置（无需管理员权限）。
    $candidates.Add((Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'))

    $command = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($command) {
        $candidates.Add($command.Source)
    }

    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    throw '未找到 dotnet 可执行文件。请安装 .NET 10 SDK：https://dotnet.microsoft.com/download/dotnet/10.0'
}

function Invoke-Dotnet {
    param([string[]]$Arguments)

    Write-Host "dotnet $($Arguments -join ' ')" -ForegroundColor DarkGray
    & $script:DotnetPath @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') 失败，退出码 $LASTEXITCODE。"
    }
}

# 环境准备：固定 SDK 路径，并按 global.json 校验版本。
$script:DotnetPath = Resolve-DotnetPath
# apphost 从 DOTNET_ROOT 解析运行时；先设置可避免"直接运行 exe 找不到 .NET"。
$env:DOTNET_ROOT = Split-Path -Parent $script:DotnetPath
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_UI_LANGUAGE = 'zh-Hans'

Write-Step '环境'
Write-Host "仓库根目录 : $script:RepoRoot"
Write-Host "dotnet     : $script:DotnetPath"
Write-Host "SDK 版本   : $(& $script:DotnetPath --version)"
Write-Host "目标配置   : $Configuration"

$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

switch ($Task) {
    'build' {
        Write-Step '构建'
        Invoke-Dotnet @('build', $script:SolutionPath, '-c', $Configuration)
    }
    'test' {
        Write-Step '构建'
        Invoke-Dotnet @('build', $script:SolutionPath, '-c', $Configuration)
        Write-Step '测试'
        Invoke-Dotnet @('test', $script:SolutionPath, '-c', $Configuration, '--no-build')
    }
    'format' {
        Write-Step '格式校验'
        Invoke-Dotnet @('format', $script:SolutionPath, '--verify-no-changes', '--verbosity', 'minimal')
    }
    'run' {
        Write-Step '构建'
        Invoke-Dotnet @('build', $script:SolutionPath, '-c', $Configuration)
        Write-Step '启动 BiliFlow'
        Invoke-Dotnet @('run', '--project', $script:AppProject, '-c', $Configuration, '--no-build')
    }
    'all' {
        Write-Step '构建'
        Invoke-Dotnet @('build', $script:SolutionPath, '-c', $Configuration)
        Write-Step '测试'
        Invoke-Dotnet @('test', $script:SolutionPath, '-c', $Configuration, '--no-build')
        Write-Step '格式校验'
        Invoke-Dotnet @('format', $script:SolutionPath, '--verify-no-changes', '--verbosity', 'minimal')
    }
}

$stopwatch.Stop()
Write-Step '完成'
Write-Host ("任务 {0} 成功，耗时 {1:N1} 秒。" -f $Task, $stopwatch.Elapsed.TotalSeconds) -ForegroundColor Green
