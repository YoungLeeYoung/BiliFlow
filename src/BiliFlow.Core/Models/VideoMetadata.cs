namespace BiliFlow.Core.Models;

/// <summary>一次元数据探测的结果。</summary>
public sealed record VideoMetadata
{
    /// <summary>被探测的视频引用（含分 P 号）。</summary>
    public required VideoReference Reference { get; init; }

    /// <summary>视频标题。</summary>
    public required string Title { get; init; }

    /// <summary>UP 主名称。</summary>
    public string? UploaderName { get; init; }

    /// <summary>总时长（单 P 时为该 P 的时长）。</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>封面地址；取不到时为空。</summary>
    public Uri? CoverUrl { get; init; }

    /// <summary>规范网页地址。</summary>
    public required Uri WebpageUrl { get; init; }

    /// <summary>全部分 P；单 P 视频为空列表。</summary>
    public IReadOnlyList<VideoPart> Parts { get; init; } = [];

    /// <summary>合集的轻量条目，仅在选中下载时请求完整格式。</summary>
    public IReadOnlyList<CollectionVideo> Collection { get; init; } = [];

    /// <summary>当前选中分 P 的全部可用格式。</summary>
    public IReadOnlyList<VideoFormat> Formats { get; init; } = [];

    /// <summary>是否为多 P 视频。</summary>
    public bool IsMultiPart => Parts.Count > 1;

    /// <summary>时长展示文本。</summary>
    public string DurationText => Duration is null
        ? "--:--"
        : Duration.Value.TotalHours >= 1
            ? Duration.Value.ToString(@"h\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)
            : Duration.Value.ToString(@"m\:ss", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed record CollectionVideo(VideoReference Reference, string Title);
