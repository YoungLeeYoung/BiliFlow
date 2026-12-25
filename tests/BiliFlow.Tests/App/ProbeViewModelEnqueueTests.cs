using BiliFlow.App.ViewModels;
using BiliFlow.Core.Models;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.App;

/// <summary>探测页的"加入队列"：单个与全部分 P。</summary>
public sealed class ProbeViewModelEnqueueTests
{
    [Fact]
    public async Task StartTracksQueuedJobAndUsesEditedDirectory()
    {
        var queue = new FakeDownloadQueue();
        var viewModel = Create(queue, BuildMetadata(partCount: 1));

        viewModel.InputText = "BV1xx411c7mD";
        await viewModel.AnalyzeCommand.ExecuteAsync(null);
        viewModel.Download.DirectoryPath = @"D:\临时";
        var started = viewModel.Download.StartCommand.ExecuteAsync(null);

        queue.Enqueued.Count.ShouldBe(1);
        queue.Enqueued[0].Title.ShouldBe("示例标题");
        queue.Enqueued[0].Quality.Height.ShouldBe(1080);
        queue.Enqueued[0].OutputDirectory.ShouldBe(viewModel.Download.DirectoryPath);
        queue.Cancel(queue.Jobs.Single().Id);
        await started.WaitAsync(TimeSpan.FromSeconds(3));
        viewModel.Download.PhaseText.ShouldBe("已取消");
    }

    [Fact]
    public async Task EnqueueAllParts_Adds_OneJob_Per_Part()
    {
        var queue = new FakeDownloadQueue();
        var viewModel = Create(queue, BuildMetadata(partCount: 3));

        viewModel.InputText = "BV1xx411c7mD";
        await viewModel.AnalyzeCommand.ExecuteAsync(null);
        await viewModel.EnqueueAllPartsCommand.ExecuteAsync(null);

        queue.Enqueued.Count.ShouldBe(3);
        queue.Enqueued.Select(spec => spec.PageIndex).ShouldBe([1, 2, 3]);
        queue.Enqueued.ShouldAllBe(spec => spec.IsMultiPart);
        queue.Enqueued[1].CanonicalUrl.ShouldContain("?p=2");
        queue.Enqueued[1].DisplayName.ShouldContain("P2");
    }

    [Fact]
    public async Task EnqueueCurrent_Does_Nothing_Without_Result()
    {
        var queue = new FakeDownloadQueue();
        var viewModel = Create(queue, BuildMetadata(partCount: 1));

        viewModel.Download.StartCommand.CanExecute(null).ShouldBeFalse();
        viewModel.EnqueueAllPartsCommand.Execute(null);

        queue.Enqueued.ShouldBeEmpty();
        viewModel.HasStatus.ShouldBeFalse();
    }

    [Fact]
    public async Task BatchSkipsUncheckedPartsAndUsesEditedFolder()
    {
        var queue = new FakeDownloadQueue();
        var vm = Create(queue, BuildMetadata(3));
        vm.InputText = "BV1xx411c7mD";
        await vm.AnalyzeCommand.ExecuteAsync(null);
        vm.Batch[1].Selected = false;
        vm.Download.DirectoryPath = @"D:\选择";
        await vm.EnqueueAllPartsCommand.ExecuteAsync(null);
        queue.Enqueued.Select(x => x.PageIndex).ShouldBe([1, 3]);
        queue.Enqueued.ShouldAllBe(x => x.OutputDirectory == @"D:\选择");
    }

    [Fact]
    public async Task MultipleLinesArePreviewedBeforeDownload()
    {
        var queue = new FakeDownloadQueue();
        var vm = Create(queue, BuildMetadata(1));
        vm.InputText = "BV1xx411c7mD\nBV1xx411c7mD\ninvalid";
        await vm.AnalyzeCommand.ExecuteAsync(null);
        vm.Batch.Count.ShouldBe(1);
        vm.StatusMessage.ShouldNotBeNull().ShouldContain("失败行号 3");
        queue.Enqueued.ShouldBeEmpty();
        await vm.EnqueueAllPartsCommand.ExecuteAsync(null);
        queue.Enqueued.Count.ShouldBe(1);
    }

    [Fact]
    public async Task NewAnalysisDetachesWithoutCancelingThePreviousJob()
    {
        var queue = new FakeDownloadQueue();
        var vm = Create(queue, BuildMetadata(1));
        vm.InputText = "BV1xx411c7mD";
        await vm.AnalyzeCommand.ExecuteAsync(null);
        var running = vm.Download.StartCommand.ExecuteAsync(null);
        await vm.AnalyzeCommand.ExecuteAsync(null);
        await running.WaitAsync(TimeSpan.FromSeconds(3));
        queue.Jobs.Single().IsFinished.ShouldBeFalse();
        vm.Download.PhaseText.ShouldBe("等待开始");
    }

    [Fact]
    public async Task CollectionProbesOnlySelectedVideosAndKeepsMediaPreferences()
    {
        var queue = new FakeDownloadQueue();
        var detail = BuildMetadata(1);
        BiliVideoId.TryParse("BV1aa411c7aa", out var other).ShouldBeTrue();
        var collection = detail with
        {
            Collection = [new CollectionVideo(new VideoReference(other!), "A"), new CollectionVideo(detail.Reference, "B")],
            Formats = [],
        };
        var provider = new FakeVideoMetadataProvider { Next = collection };
        var vm = Create(queue, collection, provider);
        vm.InputText = "https://space.bilibili.com/123/lists/456?type=series";
        await vm.AnalyzeCommand.ExecuteAsync(null);
        vm.HasBatch.ShouldBeTrue();
        vm.Batch.Count.ShouldBe(2);
        vm.Batch.ShouldAllBe(x => !x.Selected);
        await vm.EnqueueAllPartsCommand.ExecuteAsync(null);
        queue.Enqueued.ShouldBeEmpty();
        provider.Next = detail;
        vm.Batch[1].Selected = true;
        vm.SaveCover = true;
        vm.SaveDanmaku = true;
        vm.NameTemplate = "{title} - {uploader}";
        vm.SelectedContainer = vm.Containers.Single(x => x.Value == OutputContainer.M4a);
        await vm.EnqueueAllPartsCommand.ExecuteAsync(null);
        provider.RequestedUrls.Count.ShouldBe(2);
        var spec = queue.Enqueued.Single();
        spec.Reference.ShouldBe(detail.Reference);
        spec.Quality.Selector.ShouldBe("30280");
        spec.Container.ShouldBe(OutputContainer.M4a);
        spec.Extras.ShouldBe(new MediaExtras(false, true, true, vm.NameTemplate));
    }

    [Fact]
    public async Task SwitchingToAudioAndBackReusesMetadataAndKeepsDirectory()
    {
        var queue = new FakeDownloadQueue();
        var detail = BuildMetadata(1);
        var provider = new FakeVideoMetadataProvider { Next = detail };
        var vm = Create(queue, detail, provider);
        vm.InputText = detail.Reference.CanonicalUrl;
        await vm.AnalyzeCommand.ExecuteAsync(null);
        vm.Download.DirectoryPath = @"D:\M8";
        vm.SaveSubtitles = true;
        vm.NameTemplate = "{title}";
        vm.SelectedContainer = vm.Containers.Single(x => x.Value == OutputContainer.Mp3);
        vm.SelectedQuality!.IsAudioOnly.ShouldBeTrue();
        vm.NamePreview.ShouldNotBeNull().ShouldEndWith(".mp3");
        vm.SelectedContainer = vm.Containers.Single(x => x.Value == OutputContainer.Mp4);
        vm.SelectedQuality!.IsAudioOnly.ShouldBeFalse();
        vm.Download.DirectoryPath.ShouldBe(@"D:\M8");
        provider.RequestedUrls.Count.ShouldBe(1);
        var task = vm.Download.StartCommand.ExecuteAsync(null);
        queue.Enqueued.Single().Extras.Subtitles.ShouldBeTrue();
        queue.Cancel(queue.Jobs.Single().Id);
        await task.WaitAsync(TimeSpan.FromSeconds(3));
    }

    private static ProbeViewModel Create(FakeDownloadQueue queue, VideoMetadata metadata, FakeVideoMetadataProvider? provider = null)
        => new(
            provider ?? new FakeVideoMetadataProvider { Next = metadata },
            new FakeCoverImageLoader(),
            new InMemorySettingsService(),
            new TestAppPaths(Path.Combine(Path.GetTempPath(), "biliflow-tests")),
            queue,
            TestDownloads.CreateViewModel(queue: queue),
            NullLogger<ProbeViewModel>.Instance);

    private static VideoMetadata BuildMetadata(int partCount)
    {
        BiliVideoId.TryParse("BV1xx411c7mD", out var id).ShouldBeTrue();

        var parts = Enumerable.Range(1, partCount)
            .Select(page => new VideoPart(page, page == 1 ? "第一话" : $"第{page}话", TimeSpan.FromSeconds(60)))
            .ToList();

        return new VideoMetadata
        {
            Reference = new VideoReference(id!, partCount > 1 ? 1 : null),
            Title = "示例标题",
            Duration = TimeSpan.FromSeconds(245),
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
            Parts = parts,
        };
    }
}
