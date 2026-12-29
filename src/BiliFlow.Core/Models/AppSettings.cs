namespace BiliFlow.Core.Models;

/// <summary>
/// 用户设置（不可变）。持久化为 <c>%APPDATA%\BiliFlow\settings.json</c>，字段以 camelCase 枚举字符串写出，便于人工阅读与修改。
/// </summary>
public sealed record AppSettings
{
    /// <summary>当前设置架构版本，用于后续迁移。</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>允许的最小并发下载数。</summary>
    public const int MinConcurrency = 1;

    /// <summary>允许的最大并发下载数。</summary>
    public const int MaxConcurrency = 8;

    /// <summary>设置文件版本。</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>下载目录；null 表示使用默认目录。</summary>
    public string? DownloadDirectory { get; init; }

    /// <summary>同时下载的最大任务数。</summary>
    public int MaxConcurrentDownloads { get; init; } = 2;

    /// <summary>解析后优先选用的画质。</summary>
    public QualityPreset Preset { get; init; }

    /// <summary>每个下载进程的限速，单位 MiB/s。0 为不限速。</summary>
    public int RateLimitMiB { get; init; }

    /// <summary>默认输出容器。</summary>
    public OutputContainer DefaultContainer { get; init; } = OutputContainer.Mp4;

    /// <summary>取消任务时是否保留 <c>.part</c> 半成品以便续传。</summary>
    public bool KeepPartialFiles { get; init; } = true;

    public bool AutoUpdateApp { get; init; } = true;
    public bool AutoUpdateTools { get; init; } = true;

    /// <summary>是否启用用户自备的 Cookies 文件（默认关闭）。</summary>
    public bool CookiesEnabled { get; init; }

    /// <summary>Netscape 格式 Cookies 文件路径；仅当 <see cref="CookiesEnabled"/> 为真时使用。</summary>
    public string? CookiesFilePath { get; init; }

    /// <summary>用户手动指定的 yt-dlp 路径；为空时自动探测。</summary>
    public string? YtDlpPath { get; init; }

    /// <summary>用户手动指定的 FFmpeg 路径；为空时自动探测。</summary>
    public string? FfmpegPath { get; init; }

    /// <summary>最低日志级别。</summary>
    public LogLevelMinimum LogLevel { get; init; } = LogLevelMinimum.Information;

    /// <summary>界面主题。</summary>
    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>
    /// 规范化：填补缺失值、裁剪越界值。加载与保存前都必须调用，保证内存中的设置始终合法。
    /// </summary>
    /// <param name="fallbackDownloadDirectory">下载目录为空时使用的目录。</param>
    public AppSettings Normalized(string fallbackDownloadDirectory)
    {
        var directory = string.IsNullOrWhiteSpace(DownloadDirectory)
            ? fallbackDownloadDirectory
            : DownloadDirectory.Trim();

        return this with
        {
            SchemaVersion = CurrentSchemaVersion,
            DownloadDirectory = directory,
            RateLimitMiB = Math.Clamp(RateLimitMiB, 0, 1024),
            MaxConcurrentDownloads = Math.Clamp(MaxConcurrentDownloads, MinConcurrency, MaxConcurrency),
            CookiesFilePath = string.IsNullOrWhiteSpace(CookiesFilePath) ? null : CookiesFilePath.Trim(),
            YtDlpPath = string.IsNullOrWhiteSpace(YtDlpPath) ? null : YtDlpPath.Trim(),
            FfmpegPath = string.IsNullOrWhiteSpace(FfmpegPath) ? null : FfmpegPath.Trim(),
        };
    }
}
