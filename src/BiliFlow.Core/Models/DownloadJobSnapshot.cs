namespace BiliFlow.Core.Models;

/// <summary>
/// 队列任务的一次不可变快照。界面与日志只读取快照，不持有可变的任务对象，
/// 因此不会出现"界面读到一半状态被改掉"的问题。
/// </summary>
/// <param name="Id">任务 ID。</param>
/// <param name="Spec">下载描述。</param>
/// <param name="State">当前状态。</param>
/// <param name="Attempt">已尝试次数（从 1 开始；未开始时为 0）。</param>
/// <param name="Progress">最近一次进度；未开始时为空。</param>
/// <param name="Failure">失败原因；未失败时为空。</param>
/// <param name="FilePath">完成后得到的文件路径。</param>
/// <param name="QueuedAt">加入队列的时间。</param>
/// <param name="StartedAt">首次开始下载的时间。</param>
/// <param name="FinishedAt">进入终态的时间。</param>
public sealed record DownloadJobSnapshot(
    Guid Id,
    DownloadSpec Spec,
    DownloadJobState State,
    int Attempt,
    DownloadProgress? Progress,
    AppError? Failure,
    string? FilePath,
    DateTimeOffset QueuedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt)
{
    /// <summary>是否已经进入终态（不会再变化）。</summary>
    public bool IsFinished => State is DownloadJobState.Completed or DownloadJobState.Failed or DownloadJobState.Canceled;

    /// <summary>是否正在占用并发槽位。</summary>
    public bool IsActive => State is DownloadJobState.Running;

    /// <summary>标题（含分 P 序号）。</summary>
    public string Title => Spec.DisplayName;

    /// <summary>状态文案。</summary>
    public string StateText => State switch
    {
        DownloadJobState.Pausing => "正在暂停…",
        DownloadJobState.Paused => "已暂停",
        DownloadJobState.Pending => "等待中",
        DownloadJobState.Running => "下载中",
        DownloadJobState.WaitingForRetry => $"等待重试（第 {Attempt} 次失败）",
        DownloadJobState.Completed => "已完成",
        DownloadJobState.Failed => "失败",
        DownloadJobState.Canceled => "已取消",
        _ => "未知",
    };

    /// <summary>进度百分比（0–100）；未知时为 0。</summary>
    public double Percent => Progress?.Percent ?? 0;

    /// <summary>结果或失败的展示文案。</summary>
    public string? MessageText => State switch
    {
        DownloadJobState.Paused => "继续时会尝试续传，部分视频可能从头开始。",
        DownloadJobState.Completed => FilePath,
        DownloadJobState.Failed => Failure?.UserMessage,
        DownloadJobState.Canceled => "已取消，半成品文件按设置保留",
        _ => null,
    };
}
