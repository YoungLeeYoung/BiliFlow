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
    /// <param name="request">进程调用描述。</param>
    /// <param name="onStandardOutputLine">
    /// 逐行回调标准输出（按 <c>\n</c> 切行并去掉尾部 <c>\r</c>，行尾最后一段不完整的内容在进程结束时也会回调一次）。
    /// 回调在后台读取线程上执行，实现方必须快速返回、不得阻塞、不得抛异常。
    /// </param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="ProcessException">进程无法启动、超时或被取消。</exception>
    Task<ProcessResult> RunAsync(
        ProcessRequest request,
        Action<string>? onStandardOutputLine = null,
        CancellationToken cancellationToken = default);
}
