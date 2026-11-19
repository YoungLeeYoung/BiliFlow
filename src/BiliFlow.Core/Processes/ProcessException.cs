namespace BiliFlow.Core.Processes;

/// <summary>进程调用失败的分类，用于决定给用户什么提示。</summary>
public enum ProcessFailureKind
{
    /// <summary>未找到可执行文件（未安装、路径错误）。</summary>
    ExecutableNotFound,

    /// <summary>进程无法启动（权限、被占用、系统错误）。</summary>
    StartFailed,

    /// <summary>进程在超时时间内没有结束，已被强制终止。</summary>
    Timeout,

    /// <summary>调用被取消。</summary>
    Canceled,
}

/// <summary>进程调用失败时抛出的异常。调用方应据此给出可读提示，而不是暴露 Win32 错误码。</summary>
public sealed class ProcessException : Exception
{
    /// <summary>创建异常。</summary>
    public ProcessException(
        ProcessFailureKind kind,
        string message,
        string executablePath,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        ExecutablePath = executablePath;
    }

    /// <summary>失败分类。</summary>
    public ProcessFailureKind Kind { get; }

    /// <summary>出错的可执行文件路径。</summary>
    public string ExecutablePath { get; }
}
