using BiliFlow.Core.Processes;

namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 外部进程调用的唯一入口。UI 与 ViewModel 不得直接使用进程 API，
/// 所有 yt-dlp / FFmpeg 调用都必须经过此抽象，便于测试替换与统一超时/取消策略。
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// 启动进程、读取标准输出与标准错误、等待退出。
    /// </summary>
    /// <exception cref="ProcessException">进程无法启动、超时或被取消。</exception>
    Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default);
}
