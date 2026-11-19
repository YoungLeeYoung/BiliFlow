using BiliFlow.Core.Models;
using BiliFlow.Infrastructure.Download;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>
/// 进度行解析是"下载体验"的地基：这里的用例都取自真实运行观察到的行形态
/// （见 docs/adr/0002-process-cancel-and-progress.md）。
/// </summary>
public sealed class YtDlpProgressParserTests
{
    [Fact]
    public void TryParseLine_RealProgressLine_ParsesAllFields()
    {
        const string line =
            "biliflow-progress:{\"status\": \"downloading\", \"downloaded_bytes\": 1048576, " +
            "\"total_bytes\": 8388608, \"speed\": 524288.0, \"eta\": 14, \"elapsed\": 2.0, " +
            "\"filename\": \"标题 [BV1xx411c7mD].f30080.mp4\", \"tmpfilename\": \"标题 [BV1xx411c7mD].f30080.mp4.part\"}";

        YtDlpProgressParser.TryParseLine(line, out var json).ShouldBeTrue();
        json.ShouldNotBeNull();
        json!.Status.ShouldBe("downloading");
        json.DownloadedBytes.ShouldBe(1_048_576);
        json.TotalBytes.ShouldBe(8_388_608);
        json.Speed.ShouldBe(524_288d);
        json.EtaSeconds.ShouldBe(14d);
    }

    [Fact]
    public void TryParseLine_WithTrailingCarriageReturn_StillParses()
    {
        const string line = "biliflow-progress:{\"status\": \"downloading\", \"downloaded_bytes\": 10, \"total_bytes\": 100}\r";

        YtDlpProgressParser.TryParseLine(line, out var json).ShouldBeTrue();
        json!.DownloadedBytes.ShouldBe(10);
    }

    [Theory]
    [InlineData("[download]  42.3% of 8.00MiB at 512.00KiB/s ETA 00:14")]
    [InlineData("biliflow-progress:")]
    [InlineData("biliflow-progress:{不是 JSON")]
    [InlineData("[Merger] Merging formats into \"out.mp4\"")]
    [InlineData("")]
    public void TryParseLine_NonProgressLines_AreRejected(string line)
        => YtDlpProgressParser.TryParseLine(line, out var json).ShouldBeFalse();

    [Fact]
    public void ToProgress_ComputesPercentFromBytes()
    {
        var json = new YtDlpProgressJson { Status = "downloading", DownloadedBytes = 2_000_000, TotalBytes = 8_000_000 };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, "视频流", out var finished);

        finished.ShouldBeFalse();
        progress.Percent!.Value.ShouldBe(25d, 0.001);
        progress.BytesTotal.ShouldBe(8_000_000);
        progress.CurrentStreamLabel.ShouldBe("视频流");
        progress.IsTerminal.ShouldBeFalse();
    }

    [Fact]
    public void ToProgress_FallsBackToEstimatedTotal()
    {
        var json = new YtDlpProgressJson { Status = "downloading", DownloadedBytes = 5_000_000, TotalBytesEstimate = 10_000_000 };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _);

        progress.BytesTotal.ShouldBe(10_000_000);
        progress.Percent!.Value.ShouldBe(50d, 0.001);
    }

    [Fact]
    public void ToProgress_WithoutTotalSize_HasNoPercent()
    {
        var json = new YtDlpProgressJson { Status = "downloading", DownloadedBytes = 5_000_000 };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _);

        progress.Percent.ShouldBeNull();
        progress.BytesDownloaded.ShouldBe(5_000_000);
    }

    [Fact]
    public void ToProgress_FragmentProgress_ComputesPercentFromFragments()
    {
        var json = new YtDlpProgressJson
        {
            Status = "downloading",
            FragmentIndex = 3,
            FragmentCount = 8,
        };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _);

        progress.Percent!.Value.ShouldBe(50d, 0.001);
        progress.FragmentIndex.ShouldBe(3);
        progress.FragmentCount.ShouldBe(8);
    }

    [Fact]
    public void ToProgress_FinishedStatus_ReportsTerminalHundredPercent()
    {
        var json = new YtDlpProgressJson { Status = "finished", DownloadedBytes = 500, TotalBytes = 500 };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingAudio, null, out var finished);

        finished.ShouldBeTrue();
        progress.Percent.ShouldBe(100d);
    }

    [Fact]
    public void ToProgress_NullOrNegativeSpeed_IsDropped()
    {
        var json = new YtDlpProgressJson
        {
            Status = "downloading",
            DownloadedBytes = 100,
            TotalBytes = 1000,
            Speed = double.NaN,
        };

        YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _).BytesPerSecond.ShouldBeNull();

        var negative = new YtDlpProgressJson { Status = "downloading", Speed = -1 };
        YtDlpProgressParser.ToProgress(negative, DownloadPhase.DownloadingVideo, null, out _).BytesPerSecond.ShouldBeNull();
    }

    [Fact]
    public void ToProgress_ZeroOrNegativeBytes_AreTreatedAsUnknown()
    {
        var json = new YtDlpProgressJson { Status = "downloading", DownloadedBytes = 0, TotalBytes = 0 };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _);

        progress.BytesDownloaded.ShouldBeNull();
        progress.BytesTotal.ShouldBeNull();
        progress.Percent.ShouldBeNull();
    }

    [Fact]
    public void ToProgress_WithoutEta_EstimatesRemainingFromSpeed()
    {
        var json = new YtDlpProgressJson
        {
            Status = "downloading",
            DownloadedBytes = 1_000_000,
            TotalBytes = 3_000_000,
            Speed = 500_000,
        };

        var progress = YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _);

        progress.Remaining.ShouldBe(TimeSpan.FromSeconds(4));
    }

    [Fact]
    public void ToProgress_ProgressNeverExceedsHundredPercent()
    {
        var json = new YtDlpProgressJson { Status = "downloading", DownloadedBytes = 9_000_000, TotalBytes = 8_000_000 };

        YtDlpProgressParser.ToProgress(json, DownloadPhase.DownloadingVideo, null, out _).Percent.ShouldBe(100d);
    }

    [Theory]
    [InlineData(@"C:\Videos\标题 [BV1xx411c7mD].f137.mp4", "137")]
    [InlineData(@"C:\Videos\标题 [BV1xx411c7mD].f30080.m4a.part", "30080")]
    [InlineData("标题 [BV1xx411c7mD].f18.mp4", "18")]
    [InlineData(@"C:\Videos\标题 [BV1xx411c7mD].mp4", null)]
    [InlineData(@"C:\Videos\标题 [BV1xx411c7mD].part", null)]
    [InlineData("", null)]
    public void TryGetFormatId_ExtractsStreamIdFromFileName(string fileName, string? expected)
    {
        var found = YtDlpProgressParser.TryGetFormatId(fileName, out var formatId);

        found.ShouldBe(expected is not null);
        formatId.ShouldBe(expected ?? string.Empty);
    }

    [Fact]
    public void Describe_ProducesSingleLineSummary()
    {
        var json = new YtDlpProgressJson { Status = "downloading", DownloadedBytes = 1024, TotalBytes = 2048, Speed = 512 };

        YtDlpProgressParser.Describe(json).ShouldBe("status=downloading 已下载=1024 总大小=2048 速度=512");
    }
}
