using System.Text.Json.Serialization;

namespace BiliFlow.Infrastructure.Download;

/// <summary>
/// yt-dlp <c>%(progress)j</c> 输出的单行 JSON。字段名与 yt-dlp 保持一致（都是 snake_case），
/// 未知字段忽略、缺失字段为 null，绝不做默认值编造。
/// </summary>
public sealed record YtDlpProgressJson
{
    /// <summary>状态：<c>downloading</c> / <c>finished</c> / <c>error</c>。</summary>
    [JsonPropertyName("status")]
    public string? Status { get; init; }

    /// <summary>已下载字节数。</summary>
    [JsonPropertyName("downloaded_bytes")]
    public long? DownloadedBytes { get; init; }

    /// <summary>总字节数；流式下载时可能为空。</summary>
    [JsonPropertyName("total_bytes")]
    public long? TotalBytes { get; init; }

    /// <summary>总字节数的估算值。</summary>
    [JsonPropertyName("total_bytes_estimate")]
    public long? TotalBytesEstimate { get; init; }

    /// <summary>速度，单位 B/s；刚起步时可能为 null。</summary>
    [JsonPropertyName("speed")]
    public double? Speed { get; init; }

    /// <summary>预计剩余秒数。</summary>
    [JsonPropertyName("eta")]
    public double? EtaSeconds { get; init; }

    /// <summary>已耗时秒数。</summary>
    [JsonPropertyName("elapsed")]
    public double? ElapsedSeconds { get; init; }

    /// <summary>分片序号。</summary>
    [JsonPropertyName("fragment_index")]
    public int? FragmentIndex { get; init; }

    /// <summary>分片总数。</summary>
    [JsonPropertyName("fragment_count")]
    public int? FragmentCount { get; init; }

    /// <summary>目标文件名；其中的 <c>.f&lt;format_id&gt;.</c> 用于判断当前是视频流还是音频流。</summary>
    [JsonPropertyName("filename")]
    public string? FileName { get; init; }

    /// <summary>临时文件名（<c>.part</c>）。</summary>
    [JsonPropertyName("tmpfilename")]
    public string? TempFileName { get; init; }
}
