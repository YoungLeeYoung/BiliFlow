namespace BiliFlow.Core.Models;

/// <summary>队列任务的状态。状态流转由 <c>DownloadQueue</c> 单点负责，界面只做展示。</summary>
public enum DownloadJobState
{
    /// <summary>已加入队列，等待空闲槽位。</summary>
    Pending,

    /// <summary>正在下载。</summary>
    Running,

    /// <summary>失败后等待退避重试；此时**不占用**并发槽位。</summary>
    WaitingForRetry,

    /// <summary>已完成。</summary>
    Completed,

    /// <summary>已失败（重试用尽或不可重试）。</summary>
    Failed,

    /// <summary>已取消（用户主动）。</summary>
    Canceled,

    Pausing,
    Paused,
}
