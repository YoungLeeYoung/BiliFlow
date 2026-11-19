using System.Text.Json.Serialization;

namespace BiliFlow.Infrastructure.Metadata;

/// <summary>yt-dlp <c>-J</c> 输出中本项目用到的字段（其余字段忽略）。</summary>
internal sealed class YtDlpJson
{
    [JsonPropertyName("_type")]
    public string? Type { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("uploader")]
    public string? Uploader { get; set; }

    [JsonPropertyName("duration")]
    public double? Duration { get; set; }

    [JsonPropertyName("thumbnail")]
    public string? Thumbnail { get; set; }

    [JsonPropertyName("webpage_url")]
    public string? WebpageUrl { get; set; }

    [JsonPropertyName("extractor")]
    public string? Extractor { get; set; }

    [JsonPropertyName("is_live")]
    public bool? IsLive { get; set; }

    [JsonPropertyName("formats")]
    public List<YtDlpFormatJson>? Formats { get; set; }

    [JsonPropertyName("entries")]
    public List<YtDlpEntryJson>? Entries { get; set; }
}

/// <summary>播放列表条目（多 P 视频时每个分 P 一条）。</summary>
internal sealed class YtDlpEntryJson
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("duration")]
    public double? Duration { get; set; }

    [JsonPropertyName("playlist_index")]
    public int? PlaylistIndex { get; set; }
}

/// <summary>单条格式。</summary>
internal sealed class YtDlpFormatJson
{
    [JsonPropertyName("format_id")]
    public string? FormatId { get; set; }

    [JsonPropertyName("ext")]
    public string? Extension { get; set; }

    [JsonPropertyName("vcodec")]
    public string? VideoCodec { get; set; }

    [JsonPropertyName("acodec")]
    public string? AudioCodec { get; set; }

    [JsonPropertyName("width")]
    public int? Width { get; set; }

    [JsonPropertyName("height")]
    public int? Height { get; set; }

    [JsonPropertyName("fps")]
    public double? Fps { get; set; }

    [JsonPropertyName("vbr")]
    public double? VideoBitrate { get; set; }

    [JsonPropertyName("abr")]
    public double? AudioBitrate { get; set; }

    [JsonPropertyName("tbr")]
    public double? TotalBitrate { get; set; }

    [JsonPropertyName("filesize")]
    public long? FileSize { get; set; }

    [JsonPropertyName("filesize_approx")]
    public long? FileSizeApproximate { get; set; }

    [JsonPropertyName("format_note")]
    public string? FormatNote { get; set; }

    [JsonPropertyName("dynamic_range")]
    public string? DynamicRange { get; set; }

    [JsonPropertyName("audio_channels")]
    public int? AudioChannels { get; set; }
}
