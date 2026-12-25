using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliFlow.App.ViewModels;

/// <summary>
/// 队列列表里的一行。只持有快照派生出的展示字段，不持有队列内部对象；
/// 行内的取消/重试命令直接回调页面，避免在模板里做父级 DataContext 查找。
/// </summary>
public partial class QueueItemViewModel : ObservableObject
{
    private readonly Func<QueueItemViewModel, bool>? _cancel;
    private readonly Func<QueueItemViewModel, bool>? _retry;
    private readonly Action<QueueItemViewModel>? _togglePause;
    private readonly Action<QueueItemViewModel>? _runNext;

    /// <summary>创建行。</summary>
    /// <param name="snapshot">任务快照。</param>
    /// <param name="cancel">取消回调。</param>
    /// <param name="retry">重试回调。</param>
    /// <param name="togglePause">暂停或继续回调。</param>
    /// <param name="runNext">移到队首。</param>
    public QueueItemViewModel(
        DownloadJobSnapshot snapshot,
        Func<QueueItemViewModel, bool>? cancel = null,
        Func<QueueItemViewModel, bool>? retry = null,
        Action<QueueItemViewModel>? togglePause = null,
        Action<QueueItemViewModel>? runNext = null)
    {
        _cancel = cancel;
        _retry = retry;
        _togglePause = togglePause;
        _runNext = runNext;
        Apply(snapshot);
    }

    /// <summary>任务 ID。</summary>
    public Guid Id { get; private set; }

    /// <summary>标题（含分 P 序号）。</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>清晰度 / 容器 / 输出目录。</summary>
    [ObservableProperty]
    public partial string Subtitle { get; set; } = string.Empty;

    /// <summary>状态文案。</summary>
    [ObservableProperty]
    public partial string StateText { get; set; } = string.Empty;

    /// <summary>进度百分比（0–100）。</summary>
    [ObservableProperty]
    public partial double Percent { get; set; }

    /// <summary>进度详情：已下载 / 总量 · 速度。</summary>
    [ObservableProperty]
    public partial string DetailText { get; set; } = string.Empty;

    /// <summary>结果或失败原因。</summary>
    [ObservableProperty]
    public partial string? MessageText { get; set; }

    /// <summary>是否显示进度条。</summary>
    [ObservableProperty]
    public partial bool IsProgressVisible { get; set; }

    /// <summary>进度是否不确定（准备/合并阶段）。</summary>
    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PauseLabel))]
    public partial bool IsPaused { get; set; }

    [ObservableProperty]
    public partial bool CanRunNext { get; set; }

    [RelayCommand]
    private void RunNext() => _runNext?.Invoke(this);

    public string PauseLabel => IsPaused ? "继续" : "暂停";

    [RelayCommand]
    private void TogglePause() => _togglePause?.Invoke(this);

    /// <summary>是否可以取消。</summary>
    [ObservableProperty]
    public partial bool CanCancel { get; set; }

    /// <summary>是否可以重试。</summary>
    [ObservableProperty]
    public partial bool CanRetry { get; set; }

    /// <summary>是否已完成。</summary>
    [ObservableProperty]
    public partial bool IsCompleted { get; set; }

    /// <summary>是否失败。</summary>
    [ObservableProperty]
    public partial bool IsFailed { get; set; }

    /// <summary>是否已取消。</summary>
    [ObservableProperty]
    public partial bool IsCanceled { get; set; }

    /// <summary>用新的快照刷新本行。</summary>
    public void Apply(DownloadJobSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        Id = snapshot.Id;
        Title = snapshot.Title;
        Subtitle = $"{snapshot.Spec.Quality.Label} · {snapshot.Spec.Container} · {snapshot.Spec.OutputDirectory}";
        StateText = snapshot.StateText;
        Percent = snapshot.Percent;
        MessageText = snapshot.MessageText;

        IsCompleted = snapshot.State == DownloadJobState.Completed;
        IsFailed = snapshot.State == DownloadJobState.Failed;
        IsCanceled = snapshot.State == DownloadJobState.Canceled;
        CanRunNext = snapshot.State == DownloadJobState.Pending;
        IsPaused = snapshot.State == DownloadJobState.Paused;
        CanCancel = !snapshot.IsFinished && snapshot.State != DownloadJobState.Pausing;
        CanRetry = snapshot.IsFinished && !IsCompleted;

        var progress = snapshot.Progress;
        IsProgressVisible = progress is not null || snapshot.IsActive;

        var hasPercent = progress?.Percent is not null;
        IsProgressIndeterminate = !hasPercent
            && snapshot.State is DownloadJobState.Running or DownloadJobState.WaitingForRetry;

        DetailText = progress?.BytesDownloaded is not null || progress?.Percent is not null
            ? $"{DownloadTextFormatter.FormatBytePair(progress?.BytesDownloaded, progress?.BytesTotal)} · {DownloadTextFormatter.FormatSpeed(progress?.BytesPerSecond)}"
            : string.Empty;
    }

    /// <summary>取消本任务。</summary>
    [RelayCommand]
    private void Cancel() => _cancel?.Invoke(this);

    /// <summary>重试本任务。</summary>
    [RelayCommand]
    private void Retry() => _retry?.Invoke(this);
}
