using System.Diagnostics.CodeAnalysis;
using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 下载队列：有界排队、并发上限、失败退避重试、单个/全部取消。
/// 所有状态变化都通过 <see cref="JobChanged"/> 以快照形式广播，界面不需要轮询。
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "“队列”就是此接口的领域含义；改名会削弱可读性。")]
public interface IDownloadQueue
{
    /// <summary>当前队列里的全部任务（按加入顺序）。</summary>
    IReadOnlyList<DownloadJobSnapshot> Jobs { get; }

    /// <summary>任一任务的状态/进度发生变化。</summary>
    event EventHandler<DownloadJobSnapshot>? JobChanged;

    /// <summary>加入一个下载任务，返回任务 ID。</summary>
    EnqueueResult TryEnqueue(DownloadSpec spec);

    /// <summary>重试一个已失败/已取消的任务（重置尝试次数）。</summary>
    /// <param name="jobId">任务 ID。</param>
    bool Retry(Guid jobId);

    bool RunNext(Guid jobId);

    bool Pause(Guid jobId);

    bool ResumeJob(Guid jobId);

    /// <summary>取消单个任务（排队中的立即取消，运行中的终止进程树）。</summary>
    /// <param name="jobId">任务 ID。</param>
    bool Cancel(Guid jobId);

    /// <summary>取消所有未完成的任务，返回受影响的数量。</summary>
    int CancelAll();

    /// <summary>移除所有已进入终态的任务，返回移除数量。</summary>
    int ClearFinished();
}
