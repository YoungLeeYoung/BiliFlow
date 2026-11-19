using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>检测 yt-dlp / FFmpeg 的可用性、路径与版本。</summary>
public interface IToolchainService
{
    /// <summary>最近一次检测结果；尚未检测时为空。</summary>
    ToolchainStatus? LastKnown { get; }

    /// <summary>重新检测（会实际启动 <c>--version</c> / <c>-version</c>）。</summary>
    Task<ToolchainStatus> DetectAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// 读取视频元数据与可用格式。实现方必须是外部下载器的适配层，不做页面解析。
/// </summary>
public interface IVideoMetadataProvider
{
    /// <summary>探测指定视频（含分 P）。</summary>
    /// <exception cref="BiliFlowException">探测失败时抛出，携带可展示的错误。</exception>
    Task<VideoMetadata> ProbeAsync(VideoReference reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// 直接探测一个视频地址（也接受 b23.tv 短链），引用由探测结果反推。
    /// 短链的跳转交给 yt-dlp 处理，本项目不重复实现 B 站跳转逻辑。
    /// </summary>
    /// <exception cref="BiliFlowException">探测失败时抛出，携带可展示的错误。</exception>
    Task<VideoMetadata> ProbeUrlAsync(string url, CancellationToken cancellationToken = default);
}
