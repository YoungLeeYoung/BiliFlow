namespace BiliFlow.Core.Processes;

/// <summary>外部进程的执行结果。</summary>
/// <param name="ExitCode">退出码。</param>
/// <param name="StandardOutput">标准输出全文（可能被截断）。</param>
/// <param name="StandardError">标准错误全文（可能被截断）。</param>
/// <param name="WasOutputTruncated">是否有输出因超过上限而被截断。</param>
/// <param name="Duration">从启动到退出的耗时。</param>
public sealed record ProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool WasOutputTruncated,
    TimeSpan Duration)
{
    /// <summary>退出码是否为 0。</summary>
    public bool Succeeded => ExitCode == 0;

    /// <summary>把标准错误裁剪为单行摘要，用于错误提示（最多 <paramref name="maxLength"/> 个字符）。</summary>
    public string SummarizeError(int maxLength = 400)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);

        var text = string.IsNullOrWhiteSpace(StandardError) ? StandardOutput : StandardError;
        if (string.IsNullOrWhiteSpace(text))
        {
            return $"进程以退出码 {ExitCode} 结束，且没有输出。";
        }

        var singleLine = string.Join(
            ' ',
            text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        return singleLine.Length <= maxLength ? singleLine : singleLine[..maxLength] + "…";
    }
}
