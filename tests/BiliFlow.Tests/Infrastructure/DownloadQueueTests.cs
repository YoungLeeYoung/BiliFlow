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
    private sealed class QueueTestFolder : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("biliflow-queue-");

        public string DirectoryPath => _directory.FullName;

        public void Dispose() => _directory.Delete(recursive: true);
    }

    private static DownloadSpec Spec(string title = "标题")
        => new(
            Reference: new VideoReference(ParseId("BV1xx411c7mD")),
            Title: title,
            PageIndex: null,
            PartTitle: null,
            Quality: new QualityOption { Label = "1080P", Selector = "bv*+ba/b", Height = 1080 },
            Container: OutputContainer.Mp4,
            OutputDirectory: Path.Combine(@"D:\Videos", title));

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
    public async Task PriorityChangesNextJobWithoutPreemptingTheRunningDownload()
    {
        await using var queue = CreateQueue(FakeVideoDownloader.Pending(), Settings());
        var first = queue.TryEnqueue(Spec("A")).Id!.Value;
        queue.TryEnqueue(Spec("B"));
        var third = queue.TryEnqueue(Spec("C")).Id!.Value;
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].IsActive);
        queue.RunNext(third).ShouldBeTrue();
        queue.Jobs.Single(x => x.IsActive).Id.ShouldBe(first);
        queue.Cancel(first);
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[2].IsActive);
        queue.Jobs.Single(x => x.IsActive).Id.ShouldBe(third);
    }

    [Fact]
    public async Task PauseWhileWaitingToRetryPreventsAutomaticRestart()
    {
        var downloader = FakeVideoDownloader.Failing(AppError.NetworkTimeout);
        await using var queue = new DownloadQueue(downloader, Settings(), new RetryPolicy([TimeSpan.FromMilliseconds(150)]),
            new FakeDownloadJournal(), NullLogger<DownloadQueue>.Instance);
        var id = queue.TryEnqueue(Spec()).Id!.Value;
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].State == DownloadJobState.WaitingForRetry);
        queue.Pause(id).ShouldBeTrue();
        await Task.Delay(250);
        queue.Jobs.Single().State.ShouldBe(DownloadJobState.Paused);
        downloader.Requests.Count.ShouldBe(1);
        queue.Cancel(id).ShouldBeTrue();
        queue.Jobs.Single().State.ShouldBe(DownloadJobState.Canceled);
    }

    [Fact]
    public async Task PauseReleasesSlotAndResumeDoesNotDuplicateTheJob()
    {
        var downloader = FakeVideoDownloader.Pending();
        await using var queue = CreateQueue(downloader, Settings());
        var first = queue.TryEnqueue(Spec("A")).Id!.Value;
        var second = queue.TryEnqueue(Spec("B")).Id!.Value;
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].IsActive);
        queue.Pause(first).ShouldBeTrue();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[1].IsActive);
        queue.Jobs[0].State.ShouldBe(DownloadJobState.Paused);
        queue.TryEnqueue(Spec("A")).Duplicate.ShouldBeTrue();
        queue.ResumeJob(first).ShouldBeTrue();
        queue.ResumeJob(first).ShouldBeFalse();
        queue.Cancel(second).ShouldBeTrue();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].IsActive);
        queue.Jobs[0].Id.ShouldBe(first);
        queue.Jobs.Count.ShouldBe(2);
    }

    [Fact]
    public async Task RestartRestoresRunningAndPendingAsPausedWithoutCookiesOrAutomaticDownloads()
    {
        using var folder = new QueueTestFolder();
        var paths = new TestAppPaths(folder.DirectoryPath);
        var store = new QueueStore(paths, NullLogger<QueueStore>.Instance);
        DownloadQueue Open(IVideoDownloader downloader) => new(downloader, Settings(), RetryPolicy.Default,
            new FakeDownloadJournal(), NullLogger<DownloadQueue>.Instance, store);

        Guid first;
        Guid second;
        await using (var queue = Open(FakeVideoDownloader.Pending()))
        {
            first = queue.TryEnqueue(Spec("A") with { CookiesFilePath = "secret.txt", Extras = new MediaExtras(true, true, true, "{title}") }).Id!.Value;
            second = queue.TryEnqueue(Spec("B")).Id!.Value;
            await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].IsActive);
            queue.Jobs[1].State.ShouldBe(DownloadJobState.Pending);
        }

        var directory = Path.Combine(paths.DataDirectory, "queue");
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            (await File.ReadAllTextAsync(file)).ShouldNotContain("secret");
        }

        await File.WriteAllTextAsync(Path.Combine(directory, "bad.json"), "{");
        var downloader = FakeVideoDownloader.Succeeding();
        await using (var queue = Open(downloader))
        {
            queue.Jobs.Select(x => x.Id).ShouldBe([first, second]);
            queue.Jobs.ShouldAllBe(x => x.State == DownloadJobState.Paused);
            downloader.Requests.ShouldBeEmpty();
            queue.Cancel(second).ShouldBeTrue();
            queue.ResumeJob(first).ShouldBeTrue();
            await TestDownloads.WaitUntilAsync(() => queue.Jobs[0].IsFinished);
            downloader.Requests.Single().CookiesFilePath.ShouldBeNull();
            downloader.Requests.Single().Extras.ShouldBe(new MediaExtras(true, true, true, "{title}"));
            downloader.Requests.Single().Quality.Selector.ShouldBe(Spec("A").Quality.Selector);
            queue.Jobs[0].State.ShouldBe(DownloadJobState.Completed);
        }

        await using var reopened = Open(downloader);
        reopened.Jobs.ShouldBeEmpty();
    }

    [Fact]
    public async Task FullQueueRejectsWithoutCreatingPhantomJobs()
    {
        await using var queue = CreateQueue(FakeVideoDownloader.Pending(), Settings());
        var results = Enumerable.Range(0, 520)
            .Select(i => queue.TryEnqueue(Spec($"item{i}"))).ToList();
        results.ShouldContain(r => !r.Id.HasValue && !r.Duplicate && r.Error != null);
        queue.Jobs.Count.ShouldBe(results.Count(r => r.Id.HasValue));
        queue.Jobs.ShouldNotContain(x => x.State == DownloadJobState.Failed);
    }

    [Fact]
    public async Task DuplicateTargetIsRejectedUntilCanceled()
    {
        await using var queue = CreateQueue(FakeVideoDownloader.Pending(), Settings());
        var first = queue.TryEnqueue(Spec());
        var duplicate = queue.TryEnqueue(Spec() with { OutputDirectory = @"d:\videos\标题\" });
        duplicate.Duplicate.ShouldBeTrue();
        duplicate.Id.ShouldBeNull();
        queue.Jobs.Count.ShouldBe(1);
        queue.Cancel(first.Id!.Value).ShouldBeTrue();
        await TestDownloads.WaitUntilAsync(() => queue.Jobs.Single().IsFinished);
        queue.TryEnqueue(Spec()).Id.ShouldNotBeNull();
    }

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

        queue.TryEnqueue(Spec("A"));
        queue.TryEnqueue(Spec("B"));
        queue.TryEnqueue(Spec("C"));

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
            queue.TryEnqueue(Spec($"J{i}"));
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

        var id = queue.TryEnqueue(Spec()).Id!.Value;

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

        queue.TryEnqueue(Spec());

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

        queue.TryEnqueue(Spec());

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

        var running = queue.TryEnqueue(Spec("运行中")).Id!.Value;
        var pending = queue.TryEnqueue(Spec("排队中")).Id!.Value;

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

        var id = queue.TryEnqueue(Spec()).Id!.Value;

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

        queue.TryEnqueue(Spec("A"));
        queue.TryEnqueue(Spec("B"));
        queue.TryEnqueue(Spec("C"));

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

        var first = queue.TryEnqueue(Spec("A")).Id!.Value;
        var second = queue.TryEnqueue(Spec("B")).Id!.Value;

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

        var id = queue.TryEnqueue(Spec()).Id!.Value;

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

        var id = queue.TryEnqueue(Spec()).Id!.Value;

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

        var id = queue.TryEnqueue(Spec()).Id!.Value;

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

        queue.TryEnqueue(Spec());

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

        queue.TryEnqueue(Spec("A"));
        queue.TryEnqueue(Spec("B"));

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
