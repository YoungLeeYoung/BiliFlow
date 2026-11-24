namespace BiliFlow.Core.Models;

/// <summary>一条下载历史的只读视图。</summary>
/// <param name="Id">记录 ID。</param>
/// <param name="VideoId">规范化 BV/av 号。</param>
/// <param name="PageIndex">分 P 序号。</param>
/// <param name="Title">视频标题。</param>
/// <param name="PartTitle">分 P 标题。</param>
/// <param name="UploaderName">UP 主。</param>
/// <param name="ThumbnailUrl">封面地址（只存 URL）。</param>
/// <param name="DurationSeconds">总时长（秒）。</param>
/// <param name="Container">容器。</param>
/// <param name="QualityLabel">清晰度展示文本。</param>
/// <param name="FilePath">最终文件路径。</param>
/// <param name="FileSizeBytes">文件体积。</param>
/// <param name="Outcome">最终结果。</param>
/// <param name="FailureCode">稳定错误码。</param>
/// <param name="FailureMessage">面向用户的错误文案。</param>
/// <param name="AttemptCount">尝试次数。</param>
/// <param name="SourceUrl">原始地址。</param>
/// <param name="CreatedAt">加入时间。</param>
/// <param name="StartedAt">首次开始时间。</param>
/// <param name="CompletedAt">结束时间。</param>
public sealed record DownloadHistoryEntry(
    Guid Id,
    string VideoId,
    int PageIndex,
    string Title,
    string? PartTitle,
    string? UploaderName,
    string? ThumbnailUrl,
    long? DurationSeconds,
    string Container,
    string? QualityLabel,
    string? FilePath,
    long? FileSizeBytes,
    DownloadOutcome Outcome,
    string? FailureCode,
    string? FailureMessage,
    int AttemptCount,
    string SourceUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt)
{
    /// <summary>展示名：多 P 时附带 P 序号。</summary>
    public string DisplayName => PageIndex > 1 || !string.IsNullOrEmpty(PartTitle)
        ? $"{Title} · P{PageIndex}"
        : Title;

    /// <summary>结果文案。</summary>
    public string OutcomeText => Outcome switch
    {
        DownloadOutcome.Completed => "已完成",
        DownloadOutcome.Failed => "失败",
        DownloadOutcome.Canceled => "已取消",
        DownloadOutcome.Interrupted => "已中断",
        _ => "进行中",
    };

    /// <summary>文件是否存在（用于界面上灰掉"打开文件夹"）。</summary>
    public bool FileExists => FilePath is { Length: > 0 } path && File.Exists(path);

    /// <summary>体积展示文本。</summary>
    public string SizeText => FileSizeBytes is null or <= 0
        ? "—"
        : FileSizeBytes.Value >= 1024L * 1024 * 1024
            ? $"{FileSizeBytes.Value / 1024.0 / 1024 / 1024:F2} GB"
            : $"{FileSizeBytes.Value / 1024.0 / 1024:F1} MB";
}

/// <summary>历史检索条件。</summary>
/// <param name="SearchText">标题 / UP 主 / 路径关键字；为空表示不过滤。</param>
/// <param name="Outcome">结果筛选；为空表示全部。</param>
/// <param name="Page">页码（1 基）。</param>
/// <param name="PageSize">每页条数。</param>
public sealed record HistoryQuery(
    string? SearchText = null,
    DownloadOutcome? Outcome = null,
    int Page = 1,
    int PageSize = 50)
{
    /// <summary>规范化后的页码。</summary>
    public int SafePage => Page < 1 ? 1 : Page;

    /// <summary>规范化后的每页条数（1–200）。</summary>
    public int SafePageSize => PageSize is < 1 ? 50 : Math.Min(PageSize, 200);
}

/// <summary>分页结果。</summary>
/// <typeparamref name="T"/>
/// <param name="Items">当前页数据。</param>
/// <param name="TotalCount">满足条件的总条数。</param>
/// <param name="Page">页码。</param>
/// <param name="PageSize">每页条数。</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    /// <summary>总页数（至少 1）。</summary>
    public int TotalPages => TotalCount == 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    /// <summary>是否有上一页。</summary>
    public bool HasPrevious => Page > 1;

    /// <summary>是否有下一页。</summary>
    public bool HasNext => Page < TotalPages;
}

/// <summary>历史统计。</summary>
/// <param name="Total">总记录数。</param>
/// <param name="Completed">完成数。</param>
/// <param name="Failed">失败数。</param>
/// <param name="Canceled">取消数。</param>
/// <param name="Interrupted">中断数。</param>
/// <param name="CompletedBytes">已完成记录的文件总字节数。</param>
public sealed record HistorySummary(
    int Total,
    int Completed,
    int Failed,
    int Canceled,
    int Interrupted,
    long CompletedBytes);
