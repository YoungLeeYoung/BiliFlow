namespace BiliFlow.Infrastructure.Data;

/// <summary>下载历史主表：一条"用户想下载的东西"的最终状态。</summary>
public sealed class DownloadItemEntity
{
    /// <summary>主键（GUID）。</summary>
    public Guid Id { get; set; }

    /// <summary>规范化 BV/av 号。</summary>
    public string VideoId { get; set; } = string.Empty;

    /// <summary>分 P 序号（单 P 为 1）。</summary>
    public int PageIndex { get; set; } = 1;

    /// <summary>视频标题。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>分 P 标题。</summary>
    public string? PartTitle { get; set; }

    /// <summary>UP 主。</summary>
    public string? UploaderName { get; set; }

    /// <summary>封面地址。</summary>
    public string? ThumbnailUrl { get; set; }

    /// <summary>总时长（秒）。</summary>
    public long? DurationSeconds { get; set; }

    /// <summary>容器（mp4 / mkv）。</summary>
    public string Container { get; set; } = "mp4";

    /// <summary>清晰度展示文本。</summary>
    public string? QualityLabel { get; set; }

    /// <summary>视频流格式 ID。</summary>
    public string? VideoFormatId { get; set; }

    /// <summary>视频编码。</summary>
    public string? VideoCodec { get; set; }

    /// <summary>音频流格式 ID。</summary>
    public string? AudioFormatId { get; set; }

    /// <summary>音频编码。</summary>
    public string? AudioCodec { get; set; }

    /// <summary>高度。</summary>
    public int? Height { get; set; }

    /// <summary>宽度。</summary>
    public int? Width { get; set; }

    /// <summary>最终文件绝对路径。</summary>
    public string? FilePath { get; set; }

    /// <summary>文件体积。</summary>
    public long? FileSizeBytes { get; set; }

    /// <summary>结果（int 存储）。</summary>
    public int Outcome { get; set; }

    /// <summary>稳定错误码。</summary>
    public string? FailureCode { get; set; }

    /// <summary>用户可读错误文案。</summary>
    public string? FailureMessage { get; set; }

    /// <summary>尝试次数。</summary>
    public int AttemptCount { get; set; }

    /// <summary>原始地址。</summary>
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>创建时间（Unix 毫秒；SQLite 无法对 DateTimeOffset 排序，故用整数存储）。</summary>
    public long CreatedAtUtc { get; set; }

    /// <summary>首次开始时间（UTC）。</summary>
    public long? StartedAtUtc { get; set; }

    /// <summary>结束时间（UTC）。</summary>
    public long? CompletedAtUtc { get; set; }

    /// <summary>最后更新时间（UTC）。</summary>
    public long LastUpdatedUtc { get; set; }

    /// <summary>尝试记录（级联删除）。</summary>
    public List<DownloadAttemptEntity> Attempts { get; } = [];
}

/// <summary>每次尝试一行，用于诊断与统计。</summary>
public sealed class DownloadAttemptEntity
{
    /// <summary>主键（GUID）。</summary>
    public Guid Id { get; set; }

    /// <summary>所属记录。</summary>
    public Guid DownloadItemId { get; set; }

    /// <summary>尝试序号（1 基）。</summary>
    public int AttemptNumber { get; set; }

    /// <summary>开始时间（UTC）。</summary>
    public long StartedAtUtc { get; set; }

    /// <summary>结束时间（UTC）。</summary>
    public long? EndedAtUtc { get; set; }

    /// <summary>结果（int 存储）。</summary>
    public int Outcome { get; set; }

    /// <summary>稳定错误码。</summary>
    public string? FailureCode { get; set; }

    /// <summary>错误文案（已脱敏）。</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>已下载字节。</summary>
    public long? BytesDownloaded { get; set; }

    /// <summary>平均速度（B/s）。</summary>
    public double? AverageSpeedBytesPerSecond { get; set; }

    /// <summary>当时的 yt-dlp 版本。</summary>
    public string? YtDlpVersion { get; set; }

    /// <summary>导航属性。</summary>
    public DownloadItemEntity? Item { get; set; }
}
