using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using BiliFlow.Infrastructure.Queue;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>队列与历史的联动：每次尝试都写一行，失败重试也记录，历史故障不影响下载。</summary>
public sealed class DownloadQueueJournalTests
{
    [Fact]
    public async Task Successful_Download_Records_One_Attempt()
    {
        var journal = new FakeDownloadJournal();
        var downloader = FakeVideoDownloader.Succeeding(@"D:\Videos\done.mp4", 1234);

        await using var queue = CreateQueue(downloader, journal);

        queue.TryEnqueue(CreateSpec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);

        journal.Begins.Count.ShouldBe(1);
        journal.Completions.Count.ShouldBe(1);
        journal.Completions[0].Outcome.ShouldBe(DownloadOutcome.Completed);
        journal.Completions[0].Attempt.ShouldBe(1);
    }

    [Fact]
    public async Task Retry_Records_Every_Attempt()
    {
        var journal = new FakeDownloadJournal();
        var attempts = 0;

        var downloader = new FakeVideoDownloader((_, _, _) =>
        {
            attempts++;
            return Task.FromResult(attempts < 2
                ? DownloadResult.Failed(AppError.NetworkTimeout)
                : DownloadResult.Success(@"D:\Videos\done.mp4", 10));
        });

        await using var queue = CreateQueue(downloader, journal);

        queue.TryEnqueue(CreateSpec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);

        journal.Begins.Select(item => item.Attempt).ShouldBe([1, 2]);
        journal.Completions.Count.ShouldBe(2);
        journal.Completions[0].Outcome.ShouldBe(DownloadOutcome.Failed);
        journal.Completions[0].Failure!.Code.ShouldBe(AppError.NetworkTimeout.Code);
        journal.Completions[1].Outcome.ShouldBe(DownloadOutcome.Completed);
    }

    [Fact]
    public async Task Cancellation_Records_Canceled_Outcome()
    {
        var journal = new FakeDownloadJournal();
        var downloader = FakeVideoDownloader.Pending();

        await using var queue = CreateQueue(downloader, journal);

        var id = queue.TryEnqueue(CreateSpec()).Id!.Value;
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Running);

        queue.Cancel(id).ShouldBeTrue();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Canceled);

        journal.Completions.Single().Outcome.ShouldBe(DownloadOutcome.Canceled);
    }

    [Fact]
    public async Task Journal_Failure_Does_Not_Break_Download()
    {
        var journal = new FakeDownloadJournal { ThrowOnWrite = true };
        var downloader = FakeVideoDownloader.Succeeding(@"D:\Videos\done.mp4", 1);

        await using var queue = CreateQueue(downloader, journal);

        queue.TryEnqueue(CreateSpec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);

        queue.Jobs[0].Failure.ShouldBeNull();
    }

    private static DownloadQueue CreateQueue(IVideoDownloader downloader, IDownloadJournal journal)
    {
        var settings = new InMemorySettingsService(new AppSettings { MaxConcurrentDownloads = 1 });

        return new DownloadQueue(
            downloader,
            settings,
            new RetryPolicy([TimeSpan.Zero]),
            journal,
            NullLogger<DownloadQueue>.Instance);
    }

    private static DownloadSpec CreateSpec()
    {
        BiliVideoId.TryParse("BV1xx411c7mD", out var id).ShouldBeTrue();

        return new DownloadSpec(
            Reference: new VideoReference(id!),
            Title: "历史联动",
            PageIndex: null,
            PartTitle: null,
            Quality: new QualityOption { Label = "1080P", Selector = "bv*+ba/b" },
            Container: OutputContainer.Mp4,
            OutputDirectory: @"D:\Videos");
    }
}
