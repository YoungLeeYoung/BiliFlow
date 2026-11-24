using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 失败重试策略：只重试"值得重试"的错误（网络、风控 412/429 等），
/// 退避时间依次为 2s / 4s / 8s（可注入，便于测试）。
/// 用尽后转 <see cref="DownloadJobState.Failed"/>，保留原因。
/// </summary>
public sealed class RetryPolicy
{
    /// <summary>默认退避序列：初始失败后等 2s、再 4s、再 8s。</summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
    ];

    private readonly TimeSpan[] _delays;

    /// <summary>创建策略。</summary>
    /// <param name="delays">退避序列；为空时使用 <see cref="DefaultDelays"/>。</param>
    public RetryPolicy(IReadOnlyList<TimeSpan>? delays = null)
    {
        _delays = delays is { Count: > 0 } ? [.. delays] : [.. DefaultDelays];
    }

    /// <summary>默认策略（2s / 4s / 8s）。</summary>
    public static RetryPolicy Default { get; } = new();

    /// <summary>最多尝试次数（首次 + 重试次数）。</summary>
    public int MaxAttempts => _delays.Length + 1;

    /// <summary>是否还应该重试。</summary>
    /// <param name="error">失败原因。</param>
    /// <param name="attempt">已经尝试过的次数（首次失败时为 1）。</param>
    public bool ShouldRetry(AppError? error, int attempt)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(attempt);

        return error is { IsRetryable: true } && attempt < MaxAttempts;
    }

    /// <summary>第 <paramref name="attempt"/> 次失败后的退避时间。</summary>
    public TimeSpan GetDelay(int attempt)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);

        return _delays[Math.Min(attempt - 1, _delays.Length - 1)];
    }
}
