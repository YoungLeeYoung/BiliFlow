namespace BiliFlow.Core.Processes;

/// <summary>
/// 一次外部进程调用的描述。参数只能通过 <see cref="Arguments"/> 逐项传递，
/// 不允许把多个参数拼成一个字符串（拼接会引入引号转义与命令注入问题）。
/// </summary>
public sealed record ProcessRequest
{
    /// <summary>可执行文件的完整路径（或 PATH 中可解析的名称）。</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>按顺序传给进程的独立参数项。</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>超时；超时后进程树会被强制终止。</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>工作目录；为空时继承当前进程。</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>标准输出最多保留的字符数，超出部分截断（防止异常进程刷爆内存）。</summary>
    public int MaxStandardOutputCharacters { get; init; } = 8 * 1024 * 1024;

    /// <summary>标准错误最多保留的字符数。</summary>
    public int MaxStandardErrorCharacters { get; init; } = 256 * 1024;
}
