using System.Text.RegularExpressions;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Toolchain;

/// <summary>
/// 解析 yt-dlp / FFmpeg 的路径与版本。查找顺序：用户指定路径 → 程序的 tools 目录 → PATH → 常见安装目录。
/// 只做"检测 + 提示"，不代替用户安装任何二进制。
/// </summary>
public sealed partial class ToolchainService : IToolchainService
{
    private static readonly string[] YtDlpFileNames = ["yt-dlp.exe", "yt-dlp"];
    private static readonly string[] FfmpegFileNames = ["ffmpeg.exe", "ffmpeg"];

    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(20);

    private readonly IProcessRunner _runner;
    private readonly IAppPaths _paths;
    private readonly IAppSettingsService _settings;
    private readonly IExecutableSearchPaths _searchPaths;
    private readonly ILogger<ToolchainService> _logger;
    private ToolchainStatus? _lastKnown;

    /// <summary>创建实例。</summary>
    public ToolchainService(
        IProcessRunner runner,
        IAppPaths paths,
        IAppSettingsService settings,
        IExecutableSearchPaths searchPaths,
        ILogger<ToolchainService> logger)
    {
        _runner = runner;
        _paths = paths;
        _settings = settings;
        _searchPaths = searchPaths;
        _logger = logger;
    }

    /// <inheritdoc />
    public ToolchainStatus? LastKnown => Volatile.Read(ref _lastKnown);

    /// <inheritdoc />
    public async Task<ToolchainStatus> DetectAsync(CancellationToken cancellationToken = default)
    {
        var ytDlp = await DetectToolAsync(ExternalToolKind.YtDlp, cancellationToken).ConfigureAwait(false);
        var ffmpeg = await DetectToolAsync(ExternalToolKind.Ffmpeg, cancellationToken).ConfigureAwait(false);

        var status = new ToolchainStatus(ytDlp, ffmpeg, DateTimeOffset.Now);
        Volatile.Write(ref _lastKnown, status);

        _logger.LogInformation(
            "工具链检测完成：yt-dlp={YtDlpAvailable}（{YtDlpVersion}），FFmpeg={FfmpegAvailable}（{FfmpegVersion}）",
            status.YtDlp.IsAvailable,
            status.YtDlp.Version ?? "未知",
            status.Ffmpeg.IsAvailable,
            status.Ffmpeg.Version ?? "未知");

        return status;
    }

    private async Task<ToolInfo> DetectToolAsync(ExternalToolKind kind, CancellationToken cancellationToken)
    {
        var configured = kind == ExternalToolKind.YtDlp
            ? _settings.Current.YtDlpPath
            : _settings.Current.FfmpegPath;

        var executablePath = ResolveExecutable(kind, configured);
        if (executablePath is null)
        {
            return new ToolInfo(kind, null, null, DescribeMissing(kind));
        }

        var (version, problem) = await ReadVersionAsync(kind, executablePath, cancellationToken).ConfigureAwait(false);
        return new ToolInfo(kind, executablePath, version, problem);
    }

    private string? ResolveExecutable(ExternalToolKind kind, string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
        {
            return configuredPath;
        }

        var fileNames = kind == ExternalToolKind.YtDlp ? YtDlpFileNames : FfmpegFileNames;

        foreach (var fileName in fileNames)
        {
            var bundled = Path.Combine(_paths.ToolsDirectory, fileName);
            if (File.Exists(bundled))
            {
                return bundled;
            }
        }

        foreach (var directory in _searchPaths.Directories)
        {
            foreach (var fileName in fileNames)
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private async Task<(string? Version, string? Problem)> ReadVersionAsync(
        ExternalToolKind kind,
        string executablePath,
        CancellationToken cancellationToken)
    {
        var arguments = kind == ExternalToolKind.YtDlp
            ? new[] { "--ignore-config", "--version" }
            : new[] { "-version" };

        try
        {
            var result = await _runner
                .RunAsync(
                    new ProcessRequest
                    {
                        ExecutablePath = executablePath,
                        Arguments = arguments,
                        Timeout = VersionTimeout,
                    },
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (!result.Succeeded)
            {
                _logger.LogWarning("读取 {Tool} 版本失败：{Reason}", executablePath, result.SummarizeError());
                return (null, $"无法读取版本信息：{result.SummarizeError(200)}");
            }

            return (ParseVersion(kind, result.StandardOutput), null);
        }
        catch (ProcessException ex)
        {
            _logger.LogWarning(ex, "运行 {Tool} 失败。", executablePath);
            return (null, ex.Message);
        }
    }

    private static string? ParseVersion(ExternalToolKind kind, string standardOutput)
    {
        if (string.IsNullOrWhiteSpace(standardOutput))
        {
            return null;
        }

        if (kind == ExternalToolKind.Ffmpeg)
        {
            var match = FfmpegVersionRegex().Match(standardOutput);
            if (match.Success)
            {
                return match.Groups[1].Value;
            }
        }

        var firstLine = standardOutput
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return firstLine;
    }

    private static string DescribeMissing(ExternalToolKind kind) => kind == ExternalToolKind.YtDlp
        ? "未找到 yt-dlp。请把 yt-dlp.exe 放到%LOCALAPPDATA%\\BiliFlow\\tools，或在“设置”页手动指定路径。"
        : "未找到 FFmpeg。请把 ffmpeg.exe 放到%LOCALAPPDATA%\\BiliFlow\\tools，或在“设置”页手动指定路径。";

    [GeneratedRegex(@"ffmpeg version (\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FfmpegVersionRegex();
}
