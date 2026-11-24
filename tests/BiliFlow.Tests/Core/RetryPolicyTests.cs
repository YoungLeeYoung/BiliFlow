using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.Core;

/// <summary>重试策略：只重试可重试错误、按 2/4/8 退避、用尽转失败。</summary>
public sealed class RetryPolicyTests
{
    [Fact]
    public void Default_Backoff_Is_Two_Four_Eight_Seconds()
    {
        var policy = RetryPolicy.Default;

        policy.MaxAttempts.ShouldBe(4);
        policy.GetDelay(1).ShouldBe(TimeSpan.FromSeconds(2));
        policy.GetDelay(2).ShouldBe(TimeSpan.FromSeconds(4));
        policy.GetDelay(3).ShouldBe(TimeSpan.FromSeconds(8));
        policy.GetDelay(4).ShouldBe(TimeSpan.FromSeconds(8));
    }

    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(true, 3, true)]
    [InlineData(true, 4, false)]
    [InlineData(false, 1, false)]
    public void ShouldRetry_Respects_Retryability_And_Limit(bool retryable, int attempt, bool expected)
    {
        var error = AppError.Unknown with { IsRetryable = retryable };

        RetryPolicy.Default.ShouldRetry(error, attempt).ShouldBe(expected);
    }

    [Fact]
    public void ShouldRetry_Is_False_Without_Error()
    {
        RetryPolicy.Default.ShouldRetry(null, 1).ShouldBeFalse();
    }

    [Fact]
    public void NonRetryable_Errors_Stop_Immediately()
    {
        foreach (var error in new[]
                 {
                     AppError.ToolMissingYtDlp,
                     AppError.ToolMissingFfmpeg,
                     AppError.Http403,
                     AppError.FormatUnavailable,
                     AppError.OutputNotWritable,
                     AppError.DiskFull,
                 })
        {
            error.IsRetryable.ShouldBeFalse(error.Code);
            RetryPolicy.Default.ShouldRetry(error, 1).ShouldBeFalse(error.Code);
        }
    }

    [Fact]
    public void Retryable_Errors_Include_Network_And_Rate_Limit()
    {
        foreach (var error in new[] { AppError.NetworkTimeout, AppError.Http412, AppError.Http429, AppError.Interrupted })
        {
            error.IsRetryable.ShouldBeTrue(error.Code);
        }
    }

    [Fact]
    public void Custom_Delays_Override_Defaults()
    {
        var policy = new RetryPolicy([TimeSpan.Zero, TimeSpan.FromMilliseconds(10)]);

        policy.MaxAttempts.ShouldBe(3);
        policy.GetDelay(1).ShouldBe(TimeSpan.Zero);
        policy.GetDelay(2).ShouldBe(TimeSpan.FromMilliseconds(10));
        policy.GetDelay(9).ShouldBe(TimeSpan.FromMilliseconds(10));
    }
}
