using System.Collections.ObjectModel;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BiliFlow.App.ViewModels;

/// <summary>
/// 下载队列页：展示每个任务的状态与进度，并提供单个/全部取消、重试与清理已结束的任务。
/// 队列事件可能来自后台线程，因此在构造时捕获同步上下文并回到界面线程更新集合。
/// </summary>
public partial class QueueViewModel : PageViewModel
{
    private readonly IDownloadQueue _queue;
    private readonly ILogger<QueueViewModel> _logger;
    private readonly SynchronizationContext? _syncContext = SynchronizationContext.Current;

    /// <summary>创建页面并载入已有任务。</summary>
    public QueueViewModel(IDownloadQueue queue, ILogger<QueueViewModel> logger)
        : base("下载队列", "任务按加入顺序执行，并发上限可在设置页调整；失败任务按 2s / 4s / 8s 自动重试。")
    {
        _queue = queue;
        _logger = logger;

        queue.JobChanged += OnJobChanged;

        foreach (var job in queue.Jobs)
        {
            Items.Add(CreateRow(job));
        }

        UpdateSummary();
    }

    /// <summary>队列任务列表（顺序与入队顺序一致）。</summary>
    public ObservableCollection<QueueItemViewModel> Items { get; } = [];

    /// <summary>是否有任务。</summary>
    [ObservableProperty]
    public partial bool HasItems { get; set; }

    /// <summary>汇总文案：总数 / 进行中 / 已完成 / 失败。</summary>
    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    /// <summary>最近一次操作结果。</summary>
    [ObservableProperty]
    public partial string? StatusText { get; set; }

    /// <summary>是否有操作结果可显示。</summary>
    [ObservableProperty]
    public partial bool HasStatus { get; set; }

    /// <summary>取消全部未完成任务。</summary>
    [RelayCommand]
    private void CancelAll()
    {
        var count = _queue.CancelAll();
        SetStatus(count == 0 ? "没有正在进行的任务。" : $"已请求取消 {count} 个任务。");
    }

    /// <summary>清理已结束的任务。</summary>
    [RelayCommand]
    private void ClearFinished()
    {
        var removed = _queue.ClearFinished();

        if (removed == 0)
        {
            SetStatus("没有可清理的任务。");
            return;
        }

        ApplyOnUi(() =>
        {
            foreach (var row in Items.Where(row => row.IsCompleted || row.IsFailed || row.IsCanceled).ToList())
            {
                Items.Remove(row);
            }

            UpdateSummary();
        });

        SetStatus($"已清理 {removed} 个任务。");
    }

    private QueueItemViewModel CreateRow(DownloadJobSnapshot snapshot)
        => new(snapshot, RequestCancel, RequestRetry);

    private bool RequestCancel(QueueItemViewModel row)
    {
        var canceled = _queue.Cancel(row.Id);
        SetStatus(canceled ? $"已请求取消：{row.Title}" : "该任务已结束，无法取消。");
        return canceled;
    }

    private bool RequestRetry(QueueItemViewModel row)
    {
        var requeued = _queue.Retry(row.Id);
        SetStatus(requeued ? $"已重新排队：{row.Title}" : "该任务无法重试。");
        return requeued;
    }

    private void OnJobChanged(object? sender, DownloadJobSnapshot snapshot)
        => ApplyOnUi(() => Apply(snapshot));

    private void Apply(DownloadJobSnapshot snapshot)
    {
        var existing = Items.FirstOrDefault(row => row.Id == snapshot.Id);

        if (existing is null)
        {
            Items.Add(CreateRow(snapshot));
        }
        else
        {
            existing.Apply(snapshot);
        }

        UpdateSummary();
    }

    private void UpdateSummary()
    {
        HasItems = Items.Count > 0;

        if (!HasItems)
        {
            SummaryText = "队列为空。";
            return;
        }

        var running = Items.Count(row => !row.IsCompleted && !row.IsFailed && !row.IsCanceled && row.CanCancel);
        var completed = Items.Count(row => row.IsCompleted);
        var failed = Items.Count(row => row.IsFailed);
        var canceled = Items.Count(row => row.IsCanceled);

        SummaryText = $"共 {Items.Count} 个任务：进行中/等待 {running} · 已完成 {completed} · 失败 {failed} · 已取消 {canceled}";
    }

    private void ApplyOnUi(Action action)
    {
        if (_syncContext is null || _syncContext == SynchronizationContext.Current)
        {
            action();
            return;
        }

        _syncContext.Post(_ => action(), null);
    }

    private void SetStatus(string message)
    {
        StatusText = message;
        HasStatus = true;
        _logger.LogDebug("队列操作：{Message}", message);
    }
}
