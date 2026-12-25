namespace BiliFlow.Core.Models;

/// <summary>
/// 一次下载尝试的不可变描述。由界面根据探测结果构造，交给 <c>IVideoDownloader</c> 执行。
/// </summary>
/// <param name="Reference">视频引用（含分 P 号）。</param>
/// <param name="Title">视频标题（用于日志与展示）。</param>
/// <param name="PageIndex">分 P 序号；单 P 视频为空。</param>
/// <param name="PartTitle">分 P 标题；未知时为空。</param>
/// <param name="Quality">用户选中的清晰度档位（含 yt-dlp 选择器）。</param>
/// <param name="Container">输出容器。</param>
/// <param name="OutputDirectory">输出目录（绝对路径）。</param>
/// <param name="IsMultiPart">是否为多 P 视频的某一 P。</param>
/// <param name="CookiesFilePath">显式启用的 Cookies 文件路径；未启用时为空。</param>
/// <param name="ExpectedSizeBytes">探测阶段估算的大小，用于磁盘空间预检；未知时为空。</param>
/// <param name="ExpectedDuration">探测阶段读到的时长，用于下载完成后的校验。</param>
/// <param name="OverwriteExisting">目标文件已存在时是否覆盖。</param>
public sealed record DownloadSpec(
    VideoReference Reference,
    string Title,
    int? PageIndex,
    string? PartTitle,
    QualityOption Quality,
    OutputContainer Container,
    string OutputDirectory,
    bool IsMultiPart = false,
    string? CookiesFilePath = null,
    long? ExpectedSizeBytes = null,
    TimeSpan? ExpectedDuration = null,
    bool OverwriteExisting = false)
{
    public MediaExtras Extras { get; init; } = new();

    /// <summary>UP 主名称；未知时为空。仅用于历史记录展示。</summary>
    public string? UploaderName { get; init; }

    /// <summary>封面地址；未知时为空。仅用于历史记录展示（不缓存图片本体）。</summary>
    public string? ThumbnailUrl { get; init; }

    /// <summary>交给 yt-dlp 的规范化地址（多 P 时带 <c>?p=N</c>）。</summary>
    public string CanonicalUrl => Reference.CanonicalUrl;

    /// <summary>日志与历史记录用的显示名，例如 <c>标题 · P3</c>。</summary>
    public string DisplayName => PageIndex is { } page && IsMultiPart
        ? $"{Title} · P{page}"
        : Title;
}
