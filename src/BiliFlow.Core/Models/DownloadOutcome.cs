namespace BiliFlow.Core.Models;

/// <summary>
/// 一条下载记录的最终结果，也是每次尝试的结果。
/// <see cref="Running"/> 只出现在尚未收尾的尝试上；进程被强杀后由启动修复改写为 <see cref="Interrupted"/>。
/// </summary>
public enum DownloadOutcome
{
    /// <summary>正在进行。</summary>
    Running = 0,

    /// <summary>已完成。</summary>
    Completed = 1,

    /// <summary>已失败（重试用尽或不可重试）。</summary>
    Failed = 2,

    /// <summary>用户取消。</summary>
    Canceled = 3,

    /// <summary>异常中断（应用被杀、断电等）。</summary>
    Interrupted = 4,
}
