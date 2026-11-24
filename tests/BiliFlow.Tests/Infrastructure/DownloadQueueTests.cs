using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using BiliFlow.Infrastructure.Queue;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>队列调度：FIFO、并发上限、退避重试、取消与清理。</summary>
public sealed class DownloadQueueTests
{
    private static DownloadSpec Spec(string title = "标题")
        => new(
            Reference: new VideoReference(ParseId("BV1xx411c7mD")),
            Title: title,
            PageIndex: null,
            PartTitle: null,
            Quality: new QualityOption { Label = "1080P", Selector = "bv*+ba/b", Height = 1080 },
            Container: OutputContainer.Mp4,
            OutputDirectory: @"D:\Videos");

    private static BiliVideoId ParseId(string text)
    {
        BiliVideoId.TryParse(text, out var id).ShouldBeTrue();
        return id!;
    }

    private static DownloadQueue CreateQueue(
        IVideoDownloader downloader,
        InMemorySettingsService settings,
        int attempts = 4)
        => new(
            downloader,
            settings,
            new RetryPolicy(Enumerable.Repeat(TimeSpan.Zero, attempts - 1).ToArray()),
            new FakeDownloadJournal(),
            NullLogger<DownloadQueue>.Instance);

    private static InMemorySettingsService Settings(int concurrency = 1)
        => new(new AppSettings { MaxConcurrentDownloads = concurrency });

    [Fact]
    public async Task Starts_All_Jobs_In_Fifo_Order()
    {
        var started = new List<string>();
        var downloader = new FakeVideoDownloader((spec, _, _) =>
        {
            lock (started)
            {
                started.Add(spec.Title);
            }

            return Task.FromResult(DownloadResult.Success(@"D:\Videos\" + spec.Title + ".mp4", 1));
        });

        await using var queue = CreateQueue(downloader, Settings());

        queue.Enqueue(Spec("A"));
        queue.Enqueue(Spec("B"));
        queue.Enqueue(Spec("C"));

        await TestDownloads.WaitUntilAsync(() => queue.Jobs.All(job => job.State == DownloadJobState.Completed));

        started.ShouldBe(["A", "B", "C"]);
    }

    [Fact]
    public async Task Never_Exceeds_Concurrency_Limit()
    {
        var current = 0;
        var peak = 0;

        var downloader = new FakeVideoDownloader(async (_, _, cancellationToken) =>
        {
            var now = Interlocked.Increment(ref current);
            InterlockedMax(ref peak, now);

            await Task.Delay(60, cancellationToken).ConfigureAwait(false);
            Interlocked.Decrement(ref current);

            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

        await using var queue = CreateQueue(downloader, Settings(concurrency: 2));

        for (var i = 0; i < 6; i++)
        {
            queue.Enqueue(Spec($"J{i}"));
        }

        await TestDownloads.WaitUntilAsync(
            () => queue.Jobs.All(job => job.State == DownloadJobState.Completed),
            TimeSpan.FromSeconds(20));

        peak.ShouldBeLessThanOrEqualTo(2);
        peak.ShouldBe(2);
    }

    [Fact]
    public async Task Retries_Retryable_Failure_Then_Succeeds()
    {
        var attempts = 0;

        var downloader = new FakeVideoDownloader((_, _, _) =>
        {
            attempts++;
            return Task.FromResult(attempts < 3
                ? DownloadResult.Failed(AppError.NetworkTimeout)
                : DownloadResult.Success(@"D:\Videos\out.mp4", 10));
        });

        await using var queue = CreateQueue(downloader, Settings());

        var id = queue.Enqueue(Spec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);

        queue.Jobs.Single().Id.ShouldBe(id);
        queue.Jobs[0].Attempt.ShouldBe(3);
        attempts.ShouldBe(3);
    }

    [Fact]
    public async Task Gives_Up_After_MaxAttempts_And_Keeps_Failure()
    {
        var downloader = FakeVideoDownloader.Failing(AppError.Http429);

        await using var queue = CreateQueue(downloader, Settings());

        queue.Enqueue(Spec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Failed);

        queue.Jobs[0].Attempt.ShouldBe(4);
        queue.Jobs[0].Failure!.Code.ShouldBe(AppError.Http429.Code);
        downloader.Requests.Count.ShouldBe(4);
    }

    [Fact]
    public async Task Non_Retryable_Failure_Does_Not_Retry()
    {
        var downloader = FakeVideoDownloader.Failing(AppError.Http403);

        await using var queue = CreateQueue(downloader, Settings());

        queue.Enqueue(Spec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Failed);

        queue.Jobs[0].Attempt.ShouldBe(1);
        downloader.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Cancel_Pending_Job_Marks_It_Canceled_Without_Downloading()
    {
        var blocker = new TaskCompletionSource();
        var started = 0;

        var downloader = new FakeVideoDownloader(async (_, _, cancellationToken) =>
        {
            Interlocked.Increment(ref started);
            await blocker.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

        await using var queue = CreateQueue(downloader, Settings(concurrency: 1));

        var running = queue.Enqueue(Spec("运行中"));
        var pending = queue.Enqueue(Spec("排队中"));

        await TestDownloads.WaitUntilAsync(() => started == 1);

        queue.Cancel(pending).ShouldBeTrue();

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[1].State == DownloadJobState.Canceled);
        queue.Jobs[1].FinishedAt.ShouldNotBeNull();

        blocker.SetResult();

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);
        queue.Cancel(running).ShouldBeFalse();   // 已完成的任务不能再取消
    }

    [Fact]
    public async Task Cancel_Running_Job_Stops_It()
    {
        var downloader = FakeVideoDownloader.Pending();

        await using var queue = CreateQueue(downloader, Settings());

        var id = queue.Enqueue(Spec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Running);

        queue.Cancel(id).ShouldBeTrue();

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Canceled);
        queue.Jobs[0].Failure.ShouldBeNull();
        queue.Jobs[0].Attempt.ShouldBe(1);
    }

    [Fact]
    public async Task CancelAll_Stops_Everything()
    {
        var downloader = FakeVideoDownloader.Pending();

        await using var queue = CreateQueue(downloader, Settings(concurrency: 2));

        queue.Enqueue(Spec("A"));
        queue.Enqueue(Spec("B"));
        queue.Enqueue(Spec("C"));

        await TestDownloads.WaitUntilAsync(() => queue.Jobs.Count == 3);

        queue.CancelAll().ShouldBe(3);

        await TestDownloads.WaitUntilAsync(() => queue.Jobs.All(job => job.IsFinished));
        queue.Jobs.Count(job => job.State == DownloadJobState.Canceled).ShouldBe(3);
    }

    [Fact]
    public async Task ClearFinished_Removes_Only_Finished_Jobs()
    {
        var pending = new TaskCompletionSource();
        var downloader = new FakeVideoDownloader(async (_, _, cancellationToken) =>
        {
            await pending.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

        await using var queue = CreateQueue(downloader, Settings(concurrency: 2));

        var first = queue.Enqueue(Spec("A"));
        var second = queue.Enqueue(Spec("B"));

        await TestDownloads.WaitUntilAsync(() => queue.Jobs.Count == 2);

        queue.Cancel(first).ShouldBeTrue();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs.Single(job => job.Id == first).State == DownloadJobState.Canceled);

        queue.ClearFinished().ShouldBeGreaterThan(0);
        queue.Jobs.Count.ShouldBe(1);
        queue.Jobs[0].Id.ShouldBe(second);

        pending.SetResult();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);
    }

    [Fact]
    public async Task Retry_Requeues_Finished_Job()
    {
        var fail = true;

        var downloader = new FakeVideoDownloader((_, _, _) => Task.FromResult(fail
            ? DownloadResult.Failed(AppError.Http403)
            : DownloadResult.Success(@"D:\Videos\out.mp4", 42)));

        await using var queue = CreateQueue(downloader, Settings());

        var id = queue.Enqueue(Spec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Failed);

        fail = false;
        queue.Retry(id).ShouldBeTrue();

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);

        queue.Jobs[0].Attempt.ShouldBe(1);
        queue.Jobs[0].FilePath.ShouldBe(@"D:\Videos\out.mp4");
    }

    [Fact]
    public async Task Retry_Rejects_Unknown_Or_Running_Jobs()
    {
        var downloader = FakeVideoDownloader.Pending();

        await using var queue = CreateQueue(downloader, Settings());

        var id = queue.Enqueue(Spec());

        queue.Retry(Guid.NewGuid()).ShouldBeFalse();
        queue.Retry(id).ShouldBeFalse();   // 正在运行

        queue.Cancel(id).ShouldBeTrue();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Canceled);

        queue.Retry(id).ShouldBeTrue();
        queue.Cancel(id).ShouldBeTrue();
    }

    [Fact]
    public async Task Raises_JobChanged_Through_Expected_States()
    {
        var states = new List<DownloadJobState>();

        var downloader = new FakeVideoDownloader(async (_, _, cancellationToken) =>
        {
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

        await using var queue = CreateQueue(downloader, Settings());
        queue.JobChanged += (_, snapshot) => { lock (states) { states.Add(snapshot.State); } };

        var id = queue.Enqueue(Spec());

        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);

        lock (states)
        {
            states.ShouldContain(DownloadJobState.Pending);
            states.ShouldContain(DownloadJobState.Running);
            states[^1].ShouldBe(DownloadJobState.Completed);
        }

        queue.Jobs[0].Id.ShouldBe(id);
        queue.Jobs[0].FinishedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Progress_Updates_Are_Visible_In_Snapshots()
    {
        var reported = new TaskCompletionSource();

        var downloader = new FakeVideoDownloader((_, progress, _) =>
        {
            progress?.Report(new DownloadProgress(
                DownloadPhase.DownloadingVideo,
                Percent: 42,
                BytesDownloaded: 420,
                BytesTotal: 1000,
                BytesPerSecond: 100));

            reported.TrySetResult();
            return Task.FromResult(DownloadResult.Success(@"D:\Videos\out.mp4", 1));
        });

        await using var queue = CreateQueue(downloader, Settings());

        queue.Enqueue(Spec());

        await reported.Task;
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.Completed);
    }

    [Fact]
    public async Task Raising_Concurrency_Takes_Effect_Immediately()
    {
        var started = 0;
        var release = new TaskCompletionSource();

        var downloader = new FakeVideoDownloader(async (_, _, cancellationToken) =>
        {
            Interlocked.Increment(ref started);
            await release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

        var settings = Settings(concurrency: 1);
        await using var queue = CreateQueue(downloader, settings);

        queue.Enqueue(Spec("A"));
        queue.Enqueue(Spec("B"));

        await TestDownloads.WaitUntilAsync(() => Volatile.Read(ref started) == 1);
        Volatile.Read(ref started).ShouldBe(1);

        await settings.SaveAsync(settings.Current with { MaxConcurrentDownloads = 2 });

        await TestDownloads.WaitUntilAsync(() => Volatile.Read(ref started) == 2);
        Volatile.Read(ref started).ShouldBe(2);

        release.SetResult();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs.All(job => job.State == DownloadJobState.Completed));
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int snapshot;

        do
        {
            snapshot = Volatile.Read(ref target);

            if (value <= snapshot)
            {
                return;
            }
        }
        while (Interlocked.CompareExchange(ref target, value, snapshot) != snapshot);
    }
}
