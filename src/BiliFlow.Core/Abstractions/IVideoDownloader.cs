using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 执行一次下载尝试：不负责重试、不负责排队、不负责持久化（这些属于 M3 的队列层）。
/// <para>
/// 契约：取消时必须抛 <see cref="OperationCanceledException"/>；预期内的失败返回
/// <see cref="DownloadResult"/>（<c>Succeeded == false</c> + <see cref="AppError"/>），不抛业务异常。
/// </para>
/// <para>进度回调可能来自任意线程；实现方负责节流，订阅方负责切回 UI 线程。</para>
/// </summary>
public interface IVideoDownloader
{
    /// <summary>执行一次下载。</summary>
    /// <param name="spec">下载描述。</param>
    /// <param name="progress">进度回调；允许为空。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<DownloadResult> DownloadAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken = default);

    /// <summary>暂停也会中止进程，但必须保留分片。下载器只在取消清理前查询原因。</summary>
    Task<DownloadResult> DownloadInterruptibleAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        Func<bool> isPausing,
        CancellationToken cancellationToken)
        => DownloadAsync(spec, progress, cancellationToken);
}
