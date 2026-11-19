using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 进度节流：限制界面刷新频率（默认 ≤ 4 次/秒），并保证同一阶段内百分比单调不减。
/// 与时间解耦（由调用方传入当前时间），因此可以用假时间做确定性测试。
/// </summary>
public sealed class ProgressThrottle
{
    /// <summary>默认最小发布间隔，对应"界面刷新 ≤ 4 次/秒"。</summary>
    public static readonly TimeSpan DefaultMinimumInterval = TimeSpan.FromMilliseconds(250);

    private readonly TimeSpan _minimumInterval;

    private bool _hasPublished;
    private DateTimeOffset _lastPublishedAt;
    private DownloadPhase? _lastPhase;
    private double? _lastPercent;

    /// <summary>创建节流器。</summary>
    /// <param name="minimumInterval">最小发布间隔；为空时使用 <see cref="DefaultMinimumInterval"/>。</param>
    public ProgressThrottle(TimeSpan? minimumInterval = null)
    {
        var interval = minimumInterval ?? DefaultMinimumInterval;
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.Zero);
        _minimumInterval = interval;
    }

    /// <summary>
    /// 判断这条进度是否应发布给界面，并更新内部状态。
    /// 以下情况一定发布：首条进度、阶段切换、阶段结束（<see cref="DownloadPhase.Completed"/>）、到达 100%。
    /// 同一阶段内百分比回退的进度会被丢弃（不发布，也不更新基准）。
    /// </summary>
    public bool ShouldPublish(DownloadProgress progress, DateTimeOffset now)
    {
        if (!_hasPublished || progress.Phase != _lastPhase || progress.IsTerminal)
        {
            Accept(progress, now);
            return true;
        }

        if (IsRegression(progress.Percent))
        {
            return false;
        }

        if (progress.Percent is >= 100)
        {
            Accept(progress, now);
            return true;
        }

        if (now - _lastPublishedAt < _minimumInterval)
        {
            return false;
        }

        Accept(progress, now);
        return true;
    }

    private bool IsRegression(double? percent)
        => percent is { } value && _lastPercent is { } last && value < last - 0.01;

    private void Accept(DownloadProgress progress, DateTimeOffset now)
    {
        var phaseChanged = progress.Phase != _lastPhase;

        _hasPublished = true;
        _lastPublishedAt = now;
        _lastPhase = progress.Phase;

        // 阶段切换时基准归零（百分比允许重新从 0 开始）；同一阶段内保持前进。
        _lastPercent = progress.Percent ?? (phaseChanged ? null : _lastPercent);
    }
}
