namespace BiliFlow.Core.Models;

/// <summary>
/// yt-dlp 报告的单条流格式（已归一化）。清晰度与编码全部来自实际探测结果，
/// 代码里不出现任何写死的清晰度档位。
/// </summary>
public sealed record VideoFormat
{
    /// <summary>yt-dlp 的格式 ID（用于 <c>-f</c> 选择器）。</summary>
    public required string FormatId { get; init; }

    /// <summary>容器扩展名，例如 <c>mp4</c> / <c>m4a</c> / <c>webm</c>；未知时为空串。</summary>
    public string Extension { get; init; } = string.Empty;

    /// <summary>视频编码，例如 <c>avc1.640028</c> / <c>hev1.1.6.L120</c> / <c>av01</c>；纯音频流为 <c>none</c> 或空。</summary>
    public string? VideoCodec { get; init; }

    /// <summary>音频编码；纯视频流为 <c>none</c> 或空。</summary>
    public string? AudioCodec { get; init; }

    /// <summary>像素宽。</summary>
    public int? Width { get; init; }

    /// <summary>像素高。</summary>
    public int? Height { get; init; }

    /// <summary>帧率。</summary>
    public double? Fps { get; init; }

    /// <summary>视频码率（kbps）。</summary>
    public double? VideoBitrateKbps { get; init; }

    /// <summary>音频码率（kbps）。</summary>
    public double? AudioBitrateKbps { get; init; }

    /// <summary>总码率（kbps）。</summary>
    public double? TotalBitrateKbps { get; init; }

    /// <summary>文件大小（字节）；直播等无长度场景可能为空。</summary>
    public long? FileSizeBytes { get; init; }

    /// <summary>yt-dlp 的 format_note，例如 <c>1080P 高码率</c>、<c>HDR</c>。</summary>
    public string? FormatNote { get; init; }

    /// <summary>动态范围标记，例如 <c>HDR</c>；SDR 时为空或 <c>SDR</c>。</summary>
    public string? DynamicRange { get; init; }

    /// <summary>音频声道数。</summary>
    public int? AudioChannels { get; init; }

    /// <summary>是否包含视频轨。</summary>
    public bool HasVideo => !IsMissingCodec(VideoCodec);

    /// <summary>是否包含音频轨。</summary>
    public bool HasAudio => !IsMissingCodec(AudioCodec);

    /// <summary>是否音视频已封装在同一条流里（无需合并）。</summary>
    public bool IsMuxed => HasVideo && HasAudio;

    /// <summary>是否为纯音频流。</summary>
    public bool IsAudioOnly => HasAudio && !HasVideo;

    /// <summary>是否为纯视频流（需要另配音轨）。</summary>
    public bool IsVideoOnly => HasVideo && !HasAudio;

    /// <summary>分辨率描述，例如 <c>1920x1080</c>；缺宽高时返回 <c>未知分辨率</c>。</summary>
    public string ResolutionText =>
        Width.HasValue && Height.HasValue ? $"{Width}x{Height}" : "未知分辨率";

    private static bool IsMissingCodec(string? codec)
        => string.IsNullOrWhiteSpace(codec)
           || string.Equals(codec, "none", StringComparison.OrdinalIgnoreCase);
}
