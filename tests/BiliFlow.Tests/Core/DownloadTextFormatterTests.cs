using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class DownloadTextFormatterTests
{
    [Theory]
    [InlineData(null, "未知")]
    [InlineData(-1L, "未知")]
    [InlineData(0L, "0 B")]
    [InlineData(512L, "512 B")]
    [InlineData(1536L, "2 KB")]
    [InlineData(1_572_864L, "1.5 MB")]
    [InlineData(2_479_257_600L, "2.31 GB")]
    public void FormatBytes_UsesBinaryUnits(long? bytes, string expected)
        => DownloadTextFormatter.FormatBytes(bytes).ShouldBe(expected);

    [Theory]
    [InlineData(null, "未知")]
    [InlineData(0d, "未知")]
    [InlineData(-5d, "未知")]
    [InlineData(double.NaN, "未知")]
    [InlineData(512d, "512 B/s")]
    [InlineData(1_258_291d, "1.2 MB/s")]
    [InlineData(3_221_225_472d, "3.00 GB/s")]
    public void FormatSpeed_RejectsUnusableValues(double? speed, string expected)
        => DownloadTextFormatter.FormatSpeed(speed).ShouldBe(expected);

    [Theory]
    [InlineData(42.34, "42.3%")]
    [InlineData(0d, "0.0%")]
    [InlineData(100d, "100.0%")]
    [InlineData(120d, "100.0%")]
    public void FormatPercent_ClampsToValidRange(double percent, string expected)
        => DownloadTextFormatter.FormatPercent(percent).ShouldBe(expected);

    [Fact]
    public void FormatPercent_Unknown_UsesDash()
        => DownloadTextFormatter.FormatPercent(null).ShouldBe("—");

    [Theory]
    [InlineData(null, "--:--")]
    [InlineData(0, "--:--")]
    [InlineData(-30, "--:--")]
    [InlineData(83, "1:23")]
    [InlineData(3725, "1:02:05")]
    public void FormatRemaining_FormatsMinutesAndHours(int? seconds, string expected)
        => DownloadTextFormatter
            .FormatRemaining(seconds is { } value ? TimeSpan.FromSeconds(value) : null)
            .ShouldBe(expected);

    [Fact]
    public void FormatRemaining_MultiDay_ShowsDaysAndHours()
        => DownloadTextFormatter.FormatRemaining(TimeSpan.FromHours(30)).ShouldBe("1天6小时");

    [Fact]
    public void FormatSummary_JoinsPercentSpeedAndRemaining()
    {
        var progress = new DownloadProgress(
            DownloadPhase.DownloadingVideo,
            Percent: 42.3,
            BytesDownloaded: 12_500_000,
            BytesTotal: 30_000_000,
            BytesPerSecond: 1_258_291,
            Remaining: TimeSpan.FromSeconds(83));

        DownloadTextFormatter.FormatSummary(progress).ShouldBe("42.3% · 1.2 MB/s · 剩余 1:23");
    }

    [Fact]
    public void FormatSummary_OmitsUnknownParts()
    {
        var progress = new DownloadProgress(DownloadPhase.PostProcessing);

        DownloadTextFormatter.FormatSummary(progress).ShouldBe("准备中…");
    }

    [Fact]
    public void FormatBytePair_ShowsBothSides()
    {
        DownloadTextFormatter.FormatBytePair(12_500_000, 30_000_000).ShouldBe("11.9 MB / 28.6 MB");
        DownloadTextFormatter.FormatBytePair(null, null).ShouldBe("未知");
        DownloadTextFormatter.FormatBytePair(1024, null).ShouldBe("1 KB / 未知");
    }
}
