namespace BiliFlow.Core.Models;

/// <summary>外部工具的种类。</summary>
public enum ExternalToolKind
{
    /// <summary>yt-dlp：负责解析与下载。</summary>
    YtDlp,

    /// <summary>FFmpeg：负责音视频合并与转封装。</summary>
    Ffmpeg,
}

/// <summary>单个外部工具的检测结果。</summary>
/// <param name="Kind">工具种类。</param>
/// <param name="ExecutablePath">解析到的完整路径；未找到时为空。</param>
/// <param name="Version">版本字符串；未找到时为空。</param>
/// <param name="Problem">不可用时的可读原因（用于界面提示）。</param>
public sealed record ToolInfo(ExternalToolKind Kind, string? ExecutablePath, string? Version, string? Problem)
{
    /// <summary>是否可用。</summary>
    public bool IsAvailable => !string.IsNullOrWhiteSpace(ExecutablePath) && string.IsNullOrWhiteSpace(Problem);

    /// <summary>工具显示名。</summary>
    public string DisplayName => Kind == ExternalToolKind.YtDlp ? "yt-dlp" : "FFmpeg";

    /// <summary>状态展示文本。</summary>
    public string StatusText => IsAvailable
        ? $"{DisplayName} {Version}（{ExecutablePath}）"
        : $"{DisplayName} 不可用：{Problem}";
}

/// <summary>一次工具链检测的完整结果。</summary>
/// <param name="YtDlp">yt-dlp 的检测结果。</param>
/// <param name="Ffmpeg">FFmpeg 的检测结果。</param>
/// <param name="CheckedAt">检测时间（本地时区的绝对时间）。</param>
public sealed record ToolchainStatus(ToolInfo YtDlp, ToolInfo Ffmpeg, DateTimeOffset CheckedAt)
{
    /// <summary>是否可以开始探测（yt-dlp 可用）。</summary>
    public bool CanProbe => YtDlp.IsAvailable;

    /// <summary>是否可以完成下载后的合并（需要 FFmpeg）。</summary>
    public bool CanMerge => Ffmpeg.IsAvailable;

    /// <summary>全部就绪。</summary>
    public bool IsReady => CanProbe && CanMerge;
}
