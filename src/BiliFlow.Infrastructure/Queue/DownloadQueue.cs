using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Queue;

/// <summary>
/// 有界等待列表 + 信号量实现的下载队列：
/// <list type="bullet">
/// <item>默认 FIFO，用户可将等待任务移至队首；</item>
/// <item>并发上限来自设置，运行中调整会即时生效（提高立即放行，降低等当前任务结束后扣减）；</item>
/// <item>失败按 <see cref="RetryPolicy"/> 退避重试，等待期间**不占**槽位；</item>
/// <item>取消单个任务只影响该任务，取消全部会逐一取消。</item>
/// </list>
/// 状态变化一律以快照事件广播，界面不轮询、也不共享可变对象。
/// </summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "“队列”就是此类型的领域含义；改名会削弱可读性。")]
public sealed class DownloadQueue : IDownloadQueue, IAsyncDisposable
{
    /// <summary>队列容量上限：超过后入队直接失败，而不是无限吃内存。</summary>
    private const int MaxQueueLength = 512;

    /// <summary>设置允许的最大并发（与 <see cref="AppSettings.MaxConcurrentDownloads"/> 一致）。</summary>
    private const int MaxConcurrency = 8;

    private readonly IVideoDownloader _downloader;
    private readonly IAppSettingsService _settings;
    private readonly RetryPolicy _retryPolicy;
    private readonly IDownloadJournal _journal;
    private readonly ILogger<DownloadQueue> _logger;

    private readonly LinkedList<Job> _ready = new();
    private readonly SemaphoreSlim _available = new(0, 1);
    private readonly SemaphoreSlim _slots;
    private readonly ConcurrentDictionary<Guid, Job> _jobs = new();
    private readonly List<Guid> _order = [];
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Task _dispatcher;
    private readonly QueueStore? _store;
    private readonly HashSet<Task> _attempts = [];

    private readonly object _gate = new();
    private readonly object _limitGate = new();

    private int _limit;
    private int _disposed;

    /// <summary>创建队列并立即开始调度。</summary>
    public DownloadQueue(
        IVideoDownloader downloader,
        IAppSettingsService settings,
        RetryPolicy retryPolicy,
        IDownloadJournal journal,
        ILogger<DownloadQueue> logger,
        QueueStore? store = null)
    {
        _downloader = downloader;
        _settings = settings;
        _retryPolicy = retryPolicy;
        _journal = journal;
        _logger = logger;

        _limit = Math.Clamp(settings.Current.MaxConcurrentDownloads, 1, MaxConcurrency);
        _slots = new SemaphoreSlim(_limit, MaxConcurrency);

        _store = store;
        if (store is not null)
        {
            foreach (var entry in store.Load())
            {
                _jobs[entry.Id] = new Job
                {
                    Id = entry.Id,
                    Spec = entry.Spec with { CookiesFilePath = null, OverwriteExisting = false },
                    QueuedAt = entry.QueuedAt,
                    State = DownloadJobState.Paused,
                    Cts = new CancellationTokenSource(),
                };
                _order.Add(entry.Id);
            }
        }

        settings.Changed += OnSettingsChanged;
        _dispatcher = Task.Run(DispatchAsync);

        _logger.LogInformation("下载队列已启动，并发上限 {Limit}。", _limit);
    }

    /// <inheritdoc />
    public event EventHandler<DownloadJobSnapshot>? JobChanged;

    /// <inheritdoc />
    public IReadOnlyList<DownloadJobSnapshot> Jobs
    {
        get
        {
            lock (_gate)
            {
                return _order
                    .Where(id => _jobs.ContainsKey(id))
                    .Select(id => Snapshot(_jobs[id]))
                    .ToList();
            }
        }
    }

    /// <inheritdoc />
    public EnqueueResult TryEnqueue(DownloadSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var job = new Job
        {
            Id = Guid.NewGuid(),
            Spec = spec,
            Cts = new CancellationTokenSource(),
            QueuedAt = DateTimeOffset.Now,
            State = DownloadJobState.Pending,
        };

        lock (_gate)
        {
            if (HasConflict(spec))
            {
                job.Cts.Dispose();
                return new(null, "此视频已在下载队列中。", true);
            }

            if (Admit(job) is { } error)
            {
                job.Cts.Dispose();
                return new(null, error);
            }

            _jobs[job.Id] = job;
            _order.Add(job.Id);
        }

        Publish(job);
        job.Published.TrySetResult();
        _logger.LogInformation("任务入队：{Name}（{Id}）。", spec.DisplayName, job.Id);
        return new(job.Id);
    }

    private string? Admit(Job job)
    {
        if (_disposed != 0 || _ready.Count >= MaxQueueLength)
        {
            return "队列已满或正在关闭，请稍后重试。";
        }

        try
        {
            _store?.Save(job.Id, job.Spec, job.QueuedAt);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "无法保存队列任务 {Id}", job.Id);
            return "无法保存任务，请检查数据目录权限和可用空间。";
        }

        SignalReady(job);
        return null;
    }

    // 在 _gate 下调用。信号只表示可能有任务，真正取得槽位后才选择队首。
    private void SignalReady(Job job)
    {
        _ready.AddLast(job);
        if (_available.CurrentCount == 0)
        {
            _available.Release();
        }
    }

    public bool RunNext(Guid jobId)
    {
        lock (_gate)
        {
            if (!_jobs.TryGetValue(jobId, out var job) || job.State != DownloadJobState.Pending || !_ready.Remove(job))
            {
                return false;
            }

            _ready.AddFirst(job);
            return true;
        }
    }

    private bool HasConflict(DownloadSpec spec, Guid? except = null)
    {
        // 同一分 P 的不同格式可能共享临时文件。
        return _jobs.Values.Any(other => other.Id != except && !IsFinished(other.State)
            && other.Spec.Reference.VideoId.Value == spec.Reference.VideoId.Value
            && (other.Spec.PageIndex ?? 1) == (spec.PageIndex ?? 1)
            && string.Equals(Path.TrimEndingDirectorySeparator(other.Spec.OutputDirectory),
                Path.TrimEndingDirectorySeparator(spec.OutputDirectory), StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public bool Retry(Guid jobId) => Requeue(jobId, false);

    public bool ResumeJob(Guid jobId) => Requeue(jobId, true);

    public bool Pause(Guid jobId)
    {
        Job job;
        lock (_gate)
        {
            if (!_jobs.TryGetValue(jobId, out var found) || found.Cts.IsCancellationRequested
                || found.State is not (DownloadJobState.Pending or DownloadJobState.WaitingForRetry or DownloadJobState.Running))
            {
                return false;
            }

            job = found;
            _ready.Remove(job);
            job.PauseRequested = true;
            job.State = job.State == DownloadJobState.Running ? DownloadJobState.Pausing : DownloadJobState.Paused;
        }

        Publish(job);
        try
        {
            job.Cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已经被恢复操作替换。
        }

        return true;
    }

    private bool Requeue(Guid jobId, bool resume)
    {
        Job job;

        lock (_gate)
        {
            if (!_jobs.TryGetValue(jobId, out var found)
                || (resume ? found.State != DownloadJobState.Paused : !IsFinished(found.State))
                || HasConflict(found.Spec, jobId))
            {
                return false;
            }

            // 旧的排队条目或退避计时器可能仍存在，不复用其取消令牌和可变状态。
            job = new Job
            {
                Id = jobId,
                Spec = found.Spec with
                {
                    CookiesFilePath = _settings.Current.CookiesEnabled ? _settings.Current.CookiesFilePath : null,
                },
                Cts = new CancellationTokenSource(),
                QueuedAt = resume ? found.QueuedAt : DateTimeOffset.Now,
                State = DownloadJobState.Pending,
                // 手动重试和继续从第 1 次尝试开始，使用独立历史项。
            };

            if (Admit(job) is not null)
            {
                job.Cts.Dispose();
                return false;
            }

            found.Cts.Dispose();
            _jobs[jobId] = job;
        }

        Publish(job);
        job.Published.TrySetResult();
        _logger.LogInformation("任务重新入队：{Id}。", jobId);
        return true;
    }

    /// <inheritdoc />
    public bool Cancel(Guid jobId)
    {
        Job job;

        lock (_gate)
        {
            if (!_jobs.TryGetValue(jobId, out var found) || IsFinished(found.State) || found.State == DownloadJobState.Pausing)
            {
                return false;
            }

            job = found;
        }

        var state = job.State;

        try
        {
            job.Cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        // 排队中/等待重试的任务不会被下载器回调，直接落终态；运行中的交给下载器抛 OCE 后处理。
        if (state is DownloadJobState.Pending or DownloadJobState.WaitingForRetry or DownloadJobState.Paused)
        {
            Finish(job, DownloadJobState.Canceled);
        }

        _logger.LogInformation("已请求取消任务 {Id}（当时状态 {State}）。", jobId, state);
        return true;
    }

    /// <inheritdoc />
    public int CancelAll()
    {
        var ids = Jobs.Where(job => !job.IsFinished).Select(job => job.Id).ToList();

        foreach (var id in ids)
        {
            Cancel(id);
        }

        return ids.Count;
    }

    /// <inheritdoc />
    public int ClearFinished()
    {
        var removed = 0;

        lock (_gate)
        {
            foreach (var id in _order.ToList())
            {
                if (!_jobs.TryGetValue(id, out var job) || !IsFinished(job.State))
                {
                    continue;
                }

                _jobs.TryRemove(id, out _);
                _order.Remove(id);
                job.Cts.Dispose();
                removed++;
            }
        }

        if (removed > 0)
        {
            _logger.LogInformation("已清理 {Count} 个已结束的任务。", removed);
        }

        return removed;
    }

    /// <summary>停止调度并暂停所有未完成任务。重复调用是安全的。</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        foreach (var job in Jobs)
        {
            Pause(job.Id);
        }

        _shutdown.Cancel();

        await _dispatcher.ConfigureAwait(false);

        await Task.WhenAll(_attempts).ConfigureAwait(false);
        foreach (var job in _jobs.Values)
        {
            job.Cts.Dispose();
        }

        _settings.Changed -= OnSettingsChanged;
        _available.Dispose();
        _slots.Dispose();
        _shutdown.Dispose();

        _logger.LogInformation("下载队列已停止。");
    }

    private async Task DispatchAsync()
    {
        var token = _shutdown.Token;

        try
        {
            while (true)
            {
                await _available.WaitAsync(token).ConfigureAwait(false);
                while (true)
                {
                    lock (_gate)
                    {
                        if (_ready.Count == 0)
                        {
                            break;
                        }
                    }

                    await _slots.WaitAsync(token).ConfigureAwait(false);
                    Job job;
                    lock (_gate)
                    {
                        if (_ready.First is null)
                        {
                            _slots.Release();
                            break;
                        }

                        job = _ready.First.Value;
                        _ready.RemoveFirst();
                    }

                    await job.Published.Task.WaitAsync(token).ConfigureAwait(false);
                    if (job.Cts.IsCancellationRequested)
                    {
                        _slots.Release();
                        continue;
                    }

                    // 不等待：每次尝试自己负责释放槽位（重试等待期间槽位是空闲的）。
                    _attempts.RemoveWhere(static task => task.IsCompleted);
                    _attempts.Add(RunAttemptAsync(job));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 正常关闭。
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "队列调度循环异常退出。");
        }
    }

    private async Task RunAttemptAsync(Job job)
    {
        var outcome = AttemptOutcome.Failed;
        var delay = TimeSpan.Zero;

        try
        {
            outcome = await ExecuteAttemptAsync(job).ConfigureAwait(false);

            if (outcome == AttemptOutcome.Retry)
            {
                delay = _retryPolicy.GetDelay(job.Attempt);
            }
        }
        finally
        {
            _slots.Release();
        }

        await RecordOutcomeAsync(job, outcome).ConfigureAwait(false);

        if (outcome == AttemptOutcome.Paused)
        {
            lock (_gate)
            {
                job.State = DownloadJobState.Paused;
            }

            Publish(job);
            return;
        }

        if (outcome != AttemptOutcome.Retry)
        {
            return;
        }

        try
        {
            await Task.Delay(delay, _shutdown.Token).ConfigureAwait(false);
            lock (_gate)
            {
                if (_disposed == 0 && job.State == DownloadJobState.WaitingForRetry && !job.Cts.IsCancellationRequested)
                {
                    SignalReady(job);
                }
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // DisposeAsync 已将退避中的任务暂停。
        }
    }

    private async Task<AttemptOutcome> ExecuteAttemptAsync(Job job)
    {
        lock (_gate)
        {
            if (job.Cts.IsCancellationRequested || job.PauseRequested || IsFinished(job.State))
            {
                return AttemptOutcome.Canceled;
            }

            job.Attempt++;
            job.State = DownloadJobState.Running;
            job.StartedAt ??= DateTimeOffset.Now;
            job.Failure = null;
        }

        Publish(job);

        try
        {
            job.HistoryId = await _journal
                .BeginAttemptAsync(job.Spec, job.Attempt, job.StartedAt ?? DateTimeOffset.Now, job.HistoryId, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // 历史写失败绝不影响下载。
            _logger.LogWarning(ex, "写历史（开始）失败，任务 {Id} 继续。", job.Id);
        }

        var progress = new Progress<DownloadProgress>(value => OnProgress(job, value));

        try
        {
            var result = await _downloader
                .DownloadInterruptibleAsync(job.Spec, progress, () => job.PauseRequested, job.Cts.Token)
                .ConfigureAwait(false);

            if (result.Succeeded)
            {
                lock (_gate)
                {
                    job.FilePath = result.FilePath;
                    job.FileSizeBytes = result.FileSizeBytes;
                    job.Progress = new DownloadProgress(
                        DownloadPhase.Completed,
                        Percent: 100,
                        BytesDownloaded: result.FileSizeBytes,
                        BytesTotal: result.FileSizeBytes,
                        Remaining: TimeSpan.Zero);
                }

                Finish(job, DownloadJobState.Completed);
                return AttemptOutcome.Completed;
            }

            lock (_gate)
            {
                job.Failure = result.Failure ?? AppError.Unknown;
            }
        }
        catch (OperationCanceledException)
        {
            if (job.PauseRequested)
            {
                return AttemptOutcome.Paused;
            }

            Finish(job, DownloadJobState.Canceled);
            return AttemptOutcome.Canceled;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "任务 {Id} 抛出未预期异常。", job.Id);

            lock (_gate)
            {
                job.Failure = AppError.Unknown with { UserMessage = "下载失败：" + ex.Message };
            }
        }

        if (job.PauseRequested)
        {
            return AttemptOutcome.Paused;
        }

        if (job.Cts.IsCancellationRequested)
        {
            Finish(job, DownloadJobState.Canceled);
            return AttemptOutcome.Canceled;
        }

        if (_retryPolicy.ShouldRetry(job.Failure, job.Attempt))
        {
            lock (_gate)
            {
                if (job.PauseRequested)
                {
                    return AttemptOutcome.Paused;
                }

                job.State = DownloadJobState.WaitingForRetry;
            }

            Publish(job);

            _logger.LogWarning(
                "任务 {Id} 第 {Attempt} 次失败（{Code}），等待重试。",
                job.Id,
                job.Attempt,
                job.Failure?.Code);

            return AttemptOutcome.Retry;
        }

        Finish(job, DownloadJobState.Failed);
        return AttemptOutcome.Failed;
    }

    private async Task RecordOutcomeAsync(Job job, AttemptOutcome outcome)
    {
        if (job.HistoryId is not { } itemId || itemId == Guid.Empty)
        {
            return;
        }

        // 重试时把本次尝试记为失败，记录本身会在下一次尝试开始时回到"进行中"。
        var downloadOutcome = outcome switch
        {
            AttemptOutcome.Completed => DownloadOutcome.Completed,
            AttemptOutcome.Paused => DownloadOutcome.Interrupted,
            AttemptOutcome.Canceled => DownloadOutcome.Canceled,
            _ => DownloadOutcome.Failed,
        };

        try
        {
            await _journal.CompleteAttemptAsync(
                    itemId,
                    job.Attempt,
                    downloadOutcome,
                    job.FilePath,
                    job.FileSizeBytes,
                    job.Failure,
                    DateTimeOffset.Now,
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "写历史（结束）失败，任务 {Id} 忽略。", job.Id);
        }
    }

    private void OnProgress(Job job, DownloadProgress progress)
    {
        lock (_gate)
        {
            if (job.State != DownloadJobState.Running)
            {
                return;
            }

            job.Progress = progress;
        }

        Publish(job);
    }

    private void Finish(Job job, DownloadJobState state, AppError? failure = null)
    {
        lock (_gate)
        {
            if (IsFinished(job.State))
            {
                return;
            }

            if (_jobs.TryGetValue(job.Id, out var current) && current == job)
            {
                _ready.Remove(job);
                _store?.Remove(job.Id);
            }

            job.State = state;
            job.FinishedAt = DateTimeOffset.Now;

            if (failure is not null)
            {
                job.Failure = failure;
            }
        }

        Publish(job);
    }

    private void Publish(Job job)
    {
        DownloadJobSnapshot snapshot;

        lock (_gate)
        {
            if (!_jobs.TryGetValue(job.Id, out var current) || current != job)
            {
                return;
            }

            snapshot = Snapshot(job);
        }

        try
        {
            JobChanged?.Invoke(this, snapshot);
        }
        catch (Exception ex)
        {
            // 订阅方（界面）出错不能影响队列本身。
            _logger.LogDebug(ex, "JobChanged 订阅方抛出异常，已忽略。");
        }
    }

    private static DownloadJobSnapshot Snapshot(Job job) => new(
        job.Id,
        job.Spec,
        job.State,
        job.Attempt,
        job.Progress,
        job.Failure,
        job.FilePath,
        job.QueuedAt,
        job.StartedAt,
        job.FinishedAt);

    private static bool IsFinished(DownloadJobState state)
        => state is DownloadJobState.Completed or DownloadJobState.Failed or DownloadJobState.Canceled;

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        var target = Math.Clamp(settings.MaxConcurrentDownloads, 1, MaxConcurrency);

        lock (_limitGate)
        {
            if (target == _limit)
            {
                return;
            }

            if (target > _limit)
            {
                _slots.Release(target - _limit);
                _limit = target;
            }
            else
            {
                var toConsume = _limit - target;
                _limit = target;
                _ = ConsumeSlotsAsync(toConsume);
            }

            _logger.LogInformation("并发上限调整为 {Limit}。", target);
        }
    }

    /// <summary>降低并发时逐张"吞掉"许可，等当前任务结束后才真正生效。</summary>
    private async Task ConsumeSlotsAsync(int count)
    {
        try
        {
            for (var i = 0; i < count; i++)
            {
                await _slots.WaitAsync(_shutdown.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // 关闭中，无需继续扣减。
        }
    }

    private enum AttemptOutcome
    {
        Completed,
        Paused,
        Failed,
        Canceled,
        Retry,
    }

    /// <summary>队列内部的可变任务对象；对外只暴露快照。</summary>
    private sealed class Job
    {
        public volatile bool PauseRequested;

        public TaskCompletionSource Published { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public required Guid Id { get; init; }

        public required DownloadSpec Spec { get; init; }

        public required CancellationTokenSource Cts { get; set; }

        public required DateTimeOffset QueuedAt { get; init; }

        public DownloadJobState State { get; set; }

        public int Attempt { get; set; }

        public DownloadProgress? Progress { get; set; }

        public AppError? Failure { get; set; }

        public string? FilePath { get; set; }

        public DateTimeOffset? StartedAt { get; set; }

        public DateTimeOffset? FinishedAt { get; set; }

        public Guid? HistoryId { get; set; }

        public long? FileSizeBytes { get; set; }
    }
}
