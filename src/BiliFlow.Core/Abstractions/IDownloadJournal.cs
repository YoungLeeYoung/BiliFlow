using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 下载日志写入端口：队列在每次尝试开始与结束时调用。
/// 实现方必须保证写入失败**不影响**下载本身（失败只记日志）。
/// </summary>
public interface IDownloadJournal
{
    /// <summary>记录一次尝试开始；返回记录 ID（同一条记录在重试间复用）。</summary>
    /// <param name="spec">下载描述。</param>
    /// <param name="attemptNumber">尝试序号（1 基）。</param>
    /// <param name="startedAt">开始时间。</param>
    /// <param name="itemId">已有记录 ID（重试时复用）；为空表示新建。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task<Guid> BeginAttemptAsync(
        DownloadSpec spec,
        int attemptNumber,
        DateTimeOffset startedAt,
        Guid? itemId = null,
        CancellationToken cancellationToken = default);

    /// <summary>记录一次尝试结束。</summary>
    /// <param name="itemId">记录 ID（由 <see cref="BeginAttemptAsync"/> 返回）。</param>
    /// <param name="attemptNumber">尝试序号（1 基）。</param>
    /// <param name="outcome">结果。</param>
    /// <param name="filePath">成功时的文件路径。</param>
    /// <param name="fileSizeBytes">成功时的文件体积。</param>
    /// <param name="failure">失败原因。</param>
    /// <param name="finishedAt">结束时间。</param>
    /// <param name="cancellationToken">取消标记。</param>
    Task CompleteAttemptAsync(
        Guid itemId,
        int attemptNumber,
        DownloadOutcome outcome,
        string? filePath,
        long? fileSizeBytes,
        AppError? failure,
        DateTimeOffset finishedAt,
        CancellationToken cancellationToken = default);
}
