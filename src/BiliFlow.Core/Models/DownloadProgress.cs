namespace BiliFlow.Core.Models;

/// <summary>下载阶段。阶段切换时进度百分比可以重新从 0 开始，同一阶段内不得回退。</summary>
public enum DownloadPhase
{
    /// <summary>参数构建、目录校验。</summary>
    Preparing,

    /// <summary>正在下载视频流。</summary>
    DownloadingVideo,

    /// <summary>正在下载音频流。</summary>
    DownloadingAudio,

    /// <summary>FFmpeg 合并 / 转封装。</summary>
    PostProcessing,

    /// <summary>移动、重命名、校验结果。</summary>
    Finalizing,

    /// <summary>已完成。</summary>
    Completed,
}

/// <summary>
/// 统一进度模型。界面只认这个类型，不认任何终端文本格式。
/// </summary>
/// <param name="Phase">当前阶段。</param>
/// <param name="Percent">0..100，未知为空。</param>
/// <param name="BytesDownloaded">已下载字节数。</param>
/// <param name="BytesTotal">总字节数（可能来自估算）。</param>
/// <param name="BytesPerSecond">速度，单位 B/s。</param>
/// <param name="Remaining">预计剩余时间。</param>
/// <param name="FragmentIndex">分片序号（仅分片下载时有值）。</param>
/// <param name="FragmentCount">分片总数（仅分片下载时有值）。</param>
/// <param name="CurrentStreamLabel">当前流说明，例如 <c>视频流</c>。</param>
/// <param name="Message">阶段提示文案，不参与数值计算。</param>
public readonly record struct DownloadProgress(
    DownloadPhase Phase,
    double? Percent = null,
    long? BytesDownloaded = null,
    long? BytesTotal = null,
    double? BytesPerSecond = null,
    TimeSpan? Remaining = null,
    int? FragmentIndex = null,
    int? FragmentCount = null,
    string? CurrentStreamLabel = null,
    string? Message = null)
{
    /// <summary>该阶段是否已经结束（用于界面隐藏进度条）。</summary>
    public bool IsTerminal => Phase == DownloadPhase.Completed;
}
