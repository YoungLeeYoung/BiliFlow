using BiliFlow.App.ViewModels;
using BiliFlow.Core;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.App;

public sealed class ProbeViewModelTests
{
    [Fact]
    public void Constructor_UsesContainerFromSettings()
    {
        var settings = new InMemorySettingsService(new AppSettings { DefaultContainer = OutputContainer.Mkv });

        var viewModel = Create(settings: settings);

        viewModel.SelectedContainer.ShouldNotBeNull();
        viewModel.SelectedContainer!.Value.ShouldBe(OutputContainer.Mkv);
        viewModel.Containers.Count.ShouldBe(4);
        viewModel.HasResult.ShouldBeFalse();
    }

    [Fact]
    public async Task AnalyzeAsync_InvalidInput_ShowsErrorAndRunsNoProbe()
    {
        var provider = new FakeVideoMetadataProvider();
        var viewModel = Create(provider);
        viewModel.InputText = "不是链接";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasError.ShouldBeTrue();
        viewModel.ErrorMessage.ShouldNotBeNullOrWhiteSpace();
        provider.RequestedUrls.ShouldBeEmpty("输入不合法时不应启动任何探测");
    }

    [Fact]
    public async Task AnalyzeAsync_BvInput_ProbesCanonicalUrlAndShowsMetadata()
    {
        var provider = new FakeVideoMetadataProvider { Next = BuildMetadata() };
        var viewModel = Create(provider);
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        provider.RequestedUrls.ShouldBe(["https://www.bilibili.com/video/BV1xx411c7mD"]);
        viewModel.HasResult.ShouldBeTrue();
        viewModel.HasError.ShouldBeFalse();
        viewModel.VideoTitle.ShouldBe("示例标题");
        viewModel.UploaderText.ShouldBe("示例UP主");
        viewModel.DurationText.ShouldBe("04:05");
        viewModel.VideoIdText.ShouldBe("BV1xx411c7mD");
        viewModel.VideoIdKindText.ShouldBe("BV 号");
        viewModel.HasQualities.ShouldBeTrue();
        viewModel.Qualities.Count.ShouldBeGreaterThan(0);
        viewModel.SelectedQuality.ShouldNotBeNull();
        viewModel.HasParts.ShouldBeFalse();
    }

    [Fact]
    public async Task AnalyzeAsync_MultiPart_SelectsCurrentPageAndListsParts()
    {
        var metadata = BuildMetadata() with
        {
            Reference = new VideoReference(ParseId("BV1Ab411c7Xy"), 2),
            Parts =
            [
                new VideoPart(1, "第一集", TimeSpan.FromSeconds(300)),
                new VideoPart(2, "第二集", TimeSpan.FromSeconds(420)),
            ],
        };

        var viewModel = Create(new FakeVideoMetadataProvider { Next = metadata });
        viewModel.InputText = "https://www.bilibili.com/video/BV1Ab411c7Xy?p=2";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasParts.ShouldBeTrue();
        viewModel.Parts.Count.ShouldBe(2);
        viewModel.SelectedPart.ShouldNotBeNull();
        viewModel.SelectedPart!.Page.ShouldBe(2);
        viewModel.PageText!.ShouldContain("共 2 P");
    }

    [Fact]
    public async Task AnalyzeAsync_ShortLink_ProbesShortLinkAndDerivesReference()
    {
        var provider = new FakeVideoMetadataProvider { Next = BuildMetadata() };
        var viewModel = Create(provider);
        viewModel.InputText = "https://b23.tv/abcdefg";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        provider.RequestedUrls.ShouldBe(["https://b23.tv/abcdefg"]);
        viewModel.NormalizedUrl.ShouldBe("https://www.bilibili.com/video/BV1xx411c7mD");
    }

    [Fact]
    public async Task AnalyzeAsync_ProbeFailure_ShowsFriendlyMessage()
    {
        var provider = new FakeVideoMetadataProvider
        {
            Failure = new BiliFlowException(AppError.NetworkTimeout),
        };

        var viewModel = Create(provider);
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasError.ShouldBeTrue();
        viewModel.HasResult.ShouldBeFalse();
        viewModel.ErrorMessage.ShouldBe(AppError.NetworkTimeout.UserMessage);
        viewModel.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public async Task AnalyzeCommand_Cancel_LeavesNoPartialStateAndReportsNoError()
    {
        var provider = new BlockingMetadataProvider();
        var viewModel = Create(provider);
        viewModel.InputText = "BV1xx411c7mD";

        var run = viewModel.AnalyzeCommand.ExecuteAsync(null);
        await provider.Started.Task;

        viewModel.AnalyzeCancelCommand.Execute(null);
        await run;

        viewModel.IsBusy.ShouldBeFalse();
        viewModel.HasError.ShouldBeFalse("用户取消不是错误");
        viewModel.HasResult.ShouldBeFalse();
    }

    [Fact]
    public async Task AnalyzeAsync_MetadataWithoutFormats_ShowsWarningInstead()
    {
        var metadata = BuildMetadata() with { Formats = [] };
        var viewModel = Create(new FakeVideoMetadataProvider { Next = metadata });
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasQualities.ShouldBeFalse();
        viewModel.HasWarning.ShouldBeTrue();
        viewModel.WarningMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task AnalyzeAsync_LoadsCoverThroughLoader()
    {
        var cover = new FakeCoverImageLoader { Bytes = [1, 2, 3] };
        var viewModel = Create(coverLoader: cover);
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        cover.Requested.Count.ShouldBe(1);
        viewModel.HasCover.ShouldBeTrue();
        viewModel.CoverBytes.ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task AnalyzeAsync_CoverFails_MetadataStillShown()
    {
        var cover = new FakeCoverImageLoader { Bytes = null };
        var viewModel = Create(coverLoader: cover);
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.HasCover.ShouldBeFalse();
        viewModel.HasResult.ShouldBeTrue();
        viewModel.VideoTitle.ShouldBe("示例标题");
    }

    [Fact]
    public async Task SettingsChanged_UpdatesSelectedContainer()
    {
        var settings = new InMemorySettingsService(new AppSettings { DefaultContainer = OutputContainer.Mp4 });
        var viewModel = Create(settings: settings);

        viewModel.SelectedContainer!.Value.ShouldBe(OutputContainer.Mp4);

        await settings.SaveAsync(new AppSettings { DefaultContainer = OutputContainer.Mkv });

        viewModel.SelectedContainer!.Value.ShouldBe(OutputContainer.Mkv);
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(65, "01:05")]
    [InlineData(245, "04:05")]
    [InlineData(3725, "1:02:05")]
    public async Task AnalyzeAsync_FormatsDurationReadably(int seconds, string expected)
    {
        var metadata = BuildMetadata() with { Duration = TimeSpan.FromSeconds(seconds) };
        var viewModel = Create(new FakeVideoMetadataProvider { Next = metadata });
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.DurationText.ShouldBe(expected);
    }

    [Fact]
    public async Task AnalyzeAsync_UnknownDuration_LeavesDurationEmpty()
    {
        var metadata = BuildMetadata() with { Duration = null };
        var viewModel = Create(new FakeVideoMetadataProvider { Next = metadata });
        viewModel.InputText = "BV1xx411c7mD";

        await viewModel.AnalyzeCommand.ExecuteAsync(null);

        viewModel.DurationText.ShouldBeNull();
    }

    private static ProbeViewModel Create(
        IVideoMetadataProvider? provider = null,
        FakeCoverImageLoader? coverLoader = null,
        InMemorySettingsService? settings = null)
        => new(
            provider ?? new FakeVideoMetadataProvider { Next = BuildMetadata() },
            coverLoader ?? new FakeCoverImageLoader(),
            settings ?? new InMemorySettingsService(),
            new TestAppPaths(Path.Combine(Path.GetTempPath(), "biliflow-tests")),
            new FakeDownloadQueue(),
            TestDownloads.CreateViewModel(),
            NullLogger<ProbeViewModel>.Instance);

    private static VideoMetadata BuildMetadata() => new()
    {
        Reference = new VideoReference(ParseId("BV1xx411c7mD")),
        Title = "示例标题",
        UploaderName = "示例UP主",
        Duration = TimeSpan.FromSeconds(245),
        CoverUrl = new Uri("https://i0.hdslb.com/bfs/archive/example-cover.jpg"),
        WebpageUrl = new Uri("https://www.bilibili.com/video/BV1xx411c7mD"),
        Formats =
        [
            new VideoFormat
            {
                FormatId = "137",
                Extension = "mp4",
                VideoCodec = "avc1.640028",
                AudioCodec = "none",
                Width = 1920,
                Height = 1080,
                Fps = 30,
                FileSizeBytes = 60_000_000,
            },
            new VideoFormat
            {
                FormatId = "30280",
                Extension = "m4a",
                VideoCodec = "none",
                AudioCodec = "mp4a.40.2",
                AudioBitrateKbps = 192,
                FileSizeBytes = 4_600_000,
            },
        ],
    };

    private static BiliVideoId ParseId(string value)
    {
        BiliVideoId.TryParse(value, out var id).ShouldBeTrue();
        return id!;
    }

    /// <summary>一直等待直到被取消的探测替身，用于验证取消路径。</summary>
    private sealed class BlockingMetadataProvider : BiliFlow.Core.Abstractions.IVideoMetadataProvider
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<VideoMetadata> ProbeAsync(VideoReference reference, CancellationToken cancellationToken = default)
            => ProbeUrlAsync(reference.CanonicalUrl, cancellationToken);

        public async Task<VideoMetadata> ProbeUrlAsync(string url, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException("不会走到这里");
        }
    }
}
