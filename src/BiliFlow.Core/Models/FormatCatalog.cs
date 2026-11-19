namespace BiliFlow.Core.Models;

/// <summary>用户可选的清晰度/编码档位，完全由实际探测到的格式派生而来。</summary>
public sealed record QualityOption
{
    /// <summary>展示文本，例如 <c>1080P60 · HDR · AV1 · 需合并</c>。</summary>
    public required string Label { get; init; }

    /// <summary>传给 yt-dlp <c>-f</c> 的选择器，例如 <c>137+140</c>。</summary>
    public required string Selector { get; init; }

    /// <summary>高度（像素）；未知时为空。</summary>
    public int? Height { get; init; }

    /// <summary>帧率；未知时为空。</summary>
    public double? Fps { get; init; }

    /// <summary>编码族名称，例如 <c>AVC</c> / <c>HEVC</c> / <c>AV1</c>；纯音频档位为空。</summary>
    public string? Codec { get; init; }

    /// <summary>预估总大小（字节）；未知时为空。</summary>
    public long? EstimatedSizeBytes { get; init; }

    /// <summary>是否需要 FFmpeg 合并（纯视频流 + 独立音轨）。</summary>
    public bool RequiresMerge { get; init; }

    /// <summary>是否为纯音频档位。</summary>
    public bool IsAudioOnly { get; init; }

    /// <summary>视频流格式 ID；纯音频档位为空。</summary>
    public string? VideoFormatId { get; init; }

    /// <summary>音频流格式 ID；混合流档位为空。</summary>
    public string? AudioFormatId { get; init; }

    /// <summary>大小展示文本。</summary>
    public string SizeText => EstimatedSizeBytes is null or <= 0
        ? "大小未知"
        : EstimatedSizeBytes.Value >= 1024L * 1024 * 1024
            ? $"{EstimatedSizeBytes.Value / 1024.0 / 1024 / 1024:F2} GB"
            : $"{EstimatedSizeBytes.Value / 1024.0 / 1024:F1} MB";
}

/// <summary>一次格式派生的结果：可选档位 + 需要提醒用户的说明。</summary>
/// <param name="Options">按清晰度从高到低排序的档位。</param>
/// <param name="Warning">需要提示的说明（例如"该视频只有纯视频流，需要合并"）；无则为空。</param>
public sealed record FormatCatalog(IReadOnlyList<QualityOption> Options, string? Warning)
{
    /// <summary>空目录（探测不到任何格式）。</summary>
    public static FormatCatalog Empty { get; } = new([], "未获取到任何可用格式，请重新探测。");

    /// <summary>是否有可选档位。</summary>
    public bool HasOptions => Options.Count > 0;

    /// <summary>默认选中的档位（最高清晰度）。</summary>
    public QualityOption? Default => Options.Count > 0 ? Options[0] : null;
}
