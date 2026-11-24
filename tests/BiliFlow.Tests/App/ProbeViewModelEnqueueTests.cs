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
    public async Task EnqueueCurrent_Adds_Selected_Quality()
    {
        var queue = new FakeDownloadQueue();
        var viewModel = Create(queue, BuildMetadata(partCount: 1));

        viewModel.InputText = "BV1xx411c7mD";
        await viewModel.AnalyzeCommand.ExecuteAsync(null);
        viewModel.EnqueueCurrentCommand.Execute(null);

        queue.Enqueued.Count.ShouldBe(1);
        queue.Enqueued[0].Title.ShouldBe("示例标题");
        queue.Enqueued[0].Quality.Height.ShouldBe(1080);
        queue.Enqueued[0].OutputDirectory.ShouldBe(viewModel.Download.DirectoryPath);
        viewModel.HasStatus.ShouldBeTrue();
        viewModel.StatusMessage.ShouldNotBeNull().ShouldContain("已加入队列");
    }

    [Fact]
    public async Task EnqueueAllParts_Adds_OneJob_Per_Part()
    {
        var queue = new FakeDownloadQueue();
        var viewModel = Create(queue, BuildMetadata(partCount: 3));

        viewModel.InputText = "BV1xx411c7mD";
        await viewModel.AnalyzeCommand.ExecuteAsync(null);
        viewModel.EnqueueAllPartsCommand.Execute(null);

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

        viewModel.EnqueueCurrentCommand.Execute(null);
        viewModel.EnqueueAllPartsCommand.Execute(null);

        queue.Enqueued.ShouldBeEmpty();
        viewModel.HasStatus.ShouldBeFalse();
    }

    private static ProbeViewModel Create(FakeDownloadQueue queue, VideoMetadata metadata)
        => new(
            new FakeVideoMetadataProvider { Next = metadata },
            new FakeCoverImageLoader(),
            new InMemorySettingsService(),
            new TestAppPaths(Path.Combine(Path.GetTempPath(), "biliflow-tests")),
            queue,
            TestDownloads.CreateViewModel(),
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
