using BiliFlow.App.ViewModels;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace BiliFlow.Tests.Fakes;

/// <summary>下载器替身：记录请求、按需回放进度、返回预置结果。</summary>
internal sealed class FakeVideoDownloader : IVideoDownloader
{
    private readonly Func<DownloadSpec, IProgress<DownloadProgress>?, CancellationToken, Task<DownloadResult>> _handler;

    public FakeVideoDownloader(
        Func<DownloadSpec, IProgress<DownloadProgress>?, CancellationToken, Task<DownloadResult>> handler)
        => _handler = handler;

    public List<DownloadSpec> Requests { get; } = [];

    public static FakeVideoDownloader Succeeding(string path = @"D:\Videos\out.mp4", long size = 1024)
        => new((_, _, _) => Task.FromResult(DownloadResult.Success(path, size)));

    public static FakeVideoDownloader Failing(AppError error)
        => new((_, _, _) => Task.FromResult(DownloadResult.Failed(error)));

    /// <summary>回放一串进度后成功返回。</summary>
    public static FakeVideoDownloader Reporting(
        IReadOnlyList<DownloadProgress> progresses,
        string path = @"D:\Videos\out.mp4",
        long size = 1024)
        => new((_, progress, _) =>
        {
            if (progress is not null)
            {
                foreach (var item in progresses)
                {
                    progress.Report(item);
                }
            }

            return Task.FromResult(DownloadResult.Success(path, size));
        });

    /// <summary>一直挂起直到取消（用于验证取消路径）。</summary>
    public static FakeVideoDownloader Pending()
        => new(async (_, _, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

    public Task<DownloadResult> DownloadAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(spec);
        return _handler(spec, progress, cancellationToken);
    }
}

/// <summary>固定结果的目录校验替身。</summary>
internal sealed class FakeOutputDirectoryValidator : IOutputDirectoryValidator
{
    public OutputDirectoryCheck Result { get; set; } = OutputDirectoryCheck.Ok;

    public List<string> CheckedDirectories { get; } = [];

    public OutputDirectoryCheck Validate(string directory, long? requiredBytes)
    {
        CheckedDirectories.Add(directory);
        return Result;
    }
}

/// <summary>记录被打开目录的替身。</summary>
internal sealed class FakeShellLauncher : IShellLauncher
{
    public List<string> OpenedDirectories { get; } = [];

    public void OpenDirectory(string directory) => OpenedDirectories.Add(directory);
}

/// <summary>内存队列替身：不做调度，只记录入队与状态流转，供界面与探测页测试使用。</summary>
internal sealed class FakeDownloadQueue : IDownloadQueue
{
    private readonly List<DownloadJobSnapshot> _jobs = [];

    public event EventHandler<DownloadJobSnapshot>? JobChanged;

    /// <summary>被加入队列的下载描述。</summary>
    public List<DownloadSpec> Enqueued { get; } = [];

    public IReadOnlyList<DownloadJobSnapshot> Jobs => _jobs;

    public EnqueueResult TryEnqueue(DownloadSpec spec) => new(Enqueue(spec));

    public Guid Enqueue(DownloadSpec spec)
    {
        Enqueued.Add(spec);

        var snapshot = new DownloadJobSnapshot(
            Guid.NewGuid(),
            spec,
            DownloadJobState.Pending,
            0,
            null,
            null,
            null,
            DateTimeOffset.Now,
            null,
            null);

        _jobs.Add(snapshot);
        JobChanged?.Invoke(this, snapshot);
        return snapshot.Id;
    }

    public bool RunNext(Guid jobId) => _jobs.Any(job => job.Id == jobId && job.State == DownloadJobState.Pending);

    public bool Pause(Guid jobId) => Update(jobId, x => x with { State = DownloadJobState.Paused });

    public bool ResumeJob(Guid jobId) => Update(jobId, x => x with { State = DownloadJobState.Pending });

    public bool Retry(Guid jobId)
        => Update(jobId, snapshot => snapshot with
        {
            State = DownloadJobState.Pending,
            Attempt = 0,
            Failure = null,
            FilePath = null,
            FinishedAt = null,
        });

    public bool Cancel(Guid jobId)
        => Update(jobId, snapshot => snapshot with
        {
            State = DownloadJobState.Canceled,
            FinishedAt = DateTimeOffset.Now,
        });

    public int CancelAll()
    {
        var ids = _jobs.Where(job => !job.IsFinished).Select(job => job.Id).ToList();

        foreach (var id in ids)
        {
            Cancel(id);
        }

        return ids.Count;
    }

    public int ClearFinished() => _jobs.RemoveAll(job => job.IsFinished);

    /// <summary>测试用：推送任意快照（模拟后台进度/状态变化）。</summary>
    public void Push(DownloadJobSnapshot snapshot)
    {
        var index = _jobs.FindIndex(job => job.Id == snapshot.Id);

        if (index >= 0)
        {
            _jobs[index] = snapshot;
        }
        else
        {
            _jobs.Add(snapshot);
        }

        JobChanged?.Invoke(this, snapshot);
    }

    private bool Update(Guid jobId, Func<DownloadJobSnapshot, DownloadJobSnapshot> mutate)
    {
        var index = _jobs.FindIndex(job => job.Id == jobId);

        if (index < 0)
        {
            return false;
        }

        _jobs[index] = mutate(_jobs[index]);
        JobChanged?.Invoke(this, _jobs[index]);
        return true;
    }
}

/// <summary>下载相关的 ViewModel 构造辅助。</summary>
internal static class TestDownloads
{
    public static DownloadViewModel CreateViewModel(
        IVideoDownloader? downloader = null,
        FakeOutputDirectoryValidator? validator = null,
        FakeShellLauncher? shell = null,
        IToolchainService? toolchain = null,
        IDownloadQueue? queue = null)
        => new(
            queue ?? (downloader is null ? new FakeDownloadQueue() : new BiliFlow.Infrastructure.Queue.DownloadQueue(
                downloader,
                new InMemorySettingsService(),
                new BiliFlow.Core.Services.RetryPolicy([TimeSpan.Zero]),
                new FakeDownloadJournal(),
                NullLogger<BiliFlow.Infrastructure.Queue.DownloadQueue>.Instance)),
            validator ?? new FakeOutputDirectoryValidator(),
            shell ?? new FakeShellLauncher(),
            toolchain ?? FakeToolchainService.Ready(),
            NullLogger<DownloadViewModel>.Instance);

    /// <summary>轮询等待条件成立（进度回调可能经由线程池派发，不能立刻断言）。</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));

        while (DateTime.UtcNow < deadline && !condition())
        {
            await Task.Delay(20).ConfigureAwait(false);
        }
    }
}
