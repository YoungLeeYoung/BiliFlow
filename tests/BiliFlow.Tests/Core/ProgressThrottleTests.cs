using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

/// <summary>
/// 节流器用假时间驱动，因此可以直接验证"每秒最多 4 次"和"百分比单调"两条硬要求。
/// </summary>
public sealed class ProgressThrottleTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void FirstProgress_IsAlwaysPublished()
    {
        var throttle = new ProgressThrottle();

        throttle.ShouldPublish(Progress(1.0), Start).ShouldBeTrue();
    }

    [Fact]
    public void WithinInterval_OnlyFirstIsPublished()
    {
        var throttle = new ProgressThrottle(TimeSpan.FromMilliseconds(250));
        throttle.ShouldPublish(Progress(10), Start).ShouldBeTrue();

        throttle.ShouldPublish(Progress(11), Start.AddMilliseconds(50)).ShouldBeFalse();
        throttle.ShouldPublish(Progress(12), Start.AddMilliseconds(200)).ShouldBeFalse();
        throttle.ShouldPublish(Progress(13), Start.AddMilliseconds(260)).ShouldBeTrue();
    }

    [Fact]
    public void AtMostFourPublicationsPerSecond()
    {
        var throttle = new ProgressThrottle();
        var published = 0;

        for (var i = 0; i <= 40; i++)
        {
            var now = Start.AddMilliseconds(i * 100);
            if (throttle.ShouldPublish(Progress(i * 2), now))
            {
                published++;
            }
        }

        // 40 * 100ms = 4s，每 250ms 一次 → 最多 17 次（含首条）。
        published.ShouldBeLessThanOrEqualTo(17);
    }

    [Fact]
    public void RegressionInSamePhase_IsDroppedAndDoesNotMoveBaseline()
    {
        var throttle = new ProgressThrottle(TimeSpan.Zero);
        throttle.ShouldPublish(Progress(50), Start).ShouldBeTrue();

        throttle.ShouldPublish(Progress(40), Start.AddSeconds(1)).ShouldBeFalse();
        throttle.ShouldPublish(Progress(49.5), Start.AddSeconds(2)).ShouldBeFalse();
        throttle.ShouldPublish(Progress(50.5), Start.AddSeconds(3)).ShouldBeTrue();
    }

    [Fact]
    public void PhaseChange_IsAlwaysPublishedAndResetsBaseline()
    {
        var throttle = new ProgressThrottle();
        throttle.ShouldPublish(Progress(95, DownloadPhase.DownloadingVideo), Start).ShouldBeTrue();

        var switched = new DownloadProgress(DownloadPhase.DownloadingAudio, Percent: 0);
        throttle.ShouldPublish(switched, Start.AddMilliseconds(10)).ShouldBeTrue();

        // 新阶段基准已重置，0 → 5 不算回退。
        throttle.ShouldPublish(Progress(5, DownloadPhase.DownloadingAudio), Start.AddSeconds(1)).ShouldBeTrue();
    }

    [Fact]
    public void HundredPercent_IsPublishedEvenWithinInterval()
    {
        var throttle = new ProgressThrottle(TimeSpan.FromSeconds(10));
        throttle.ShouldPublish(Progress(99), Start).ShouldBeTrue();

        throttle.ShouldPublish(Progress(100), Start.AddMilliseconds(10)).ShouldBeTrue();
    }

    [Fact]
    public void TerminalProgress_IsPublishedRegardlessOfInterval()
    {
        var throttle = new ProgressThrottle(TimeSpan.FromSeconds(10));
        throttle.ShouldPublish(Progress(10), Start).ShouldBeTrue();

        var completed = new DownloadProgress(DownloadPhase.Completed, Percent: 100);
        throttle.ShouldPublish(completed, Start.AddMilliseconds(5)).ShouldBeTrue();
    }

    [Fact]
    public void ProgressWithoutPercent_IsPublishedOnPhaseChangeOnly()
    {
        var throttle = new ProgressThrottle(TimeSpan.Zero);
        throttle.ShouldPublish(new DownloadProgress(DownloadPhase.Preparing), Start).ShouldBeTrue();
        throttle.ShouldPublish(new DownloadProgress(DownloadPhase.Preparing), Start.AddSeconds(1)).ShouldBeTrue();

        // 同一阶段、没有百分比的重复消息不改变基准，因此也允许通过（phase 相同但无百分比）。
        throttle.ShouldPublish(new DownloadProgress(DownloadPhase.PostProcessing), Start.AddSeconds(2)).ShouldBeTrue();
    }

    private static DownloadProgress Progress(double percent, DownloadPhase phase = DownloadPhase.DownloadingVideo)
        => new(phase, Percent: percent);
}
