using System.Collections.ObjectModel;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BiliFlow.App.ViewModels;

/// <summary>
/// 下载历史页：分页检索（标题 / UP 主 / 路径 / BV 号）、状态筛选、打开文件夹、
/// 删除记录、删除记录并删文件（二次确认）、重新下载。
/// </summary>
public partial class HistoryViewModel : PageViewModel
{
    /// <summary>状态筛选项。</summary>
    public static readonly IReadOnlyList<OutcomeFilter> Filters =
    [
        new("全部", null),
        new("已完成", DownloadOutcome.Completed),
        new("失败", DownloadOutcome.Failed),
        new("已取消", DownloadOutcome.Canceled),
        new("已中断", DownloadOutcome.Interrupted),
    ];

    private readonly IDownloadHistoryRepository _repository;
    private readonly IDownloadQueue _queue;
    private readonly IShellLauncher _shell;
    private readonly ILogger<HistoryViewModel> _logger;
    private readonly HistoryRowActions _rowActions;

    /// <summary>创建页面并载入第一页。</summary>
    public HistoryViewModel(
        IDownloadHistoryRepository repository,
        IDownloadQueue queue,
        IShellLauncher shell,
        ILogger<HistoryViewModel> logger)
        : base("下载历史", "关闭应用后历史仍然保留；可搜索、筛选、打开文件夹、删除记录或连同文件一起删除，也可以直接重新下载。")
    {
        _repository = repository;
        _queue = queue;
        _shell = shell;
        _logger = logger;
        _rowActions = new HistoryRowActions(
            OpenFolder,
            Redownload,
            DeleteRecord,
            RequestDeleteWithFile,
            CancelDeleteWithFile,
            ConfirmDeleteWithFileAsync);

        SelectedFilter = Filters[0];
        _ = LoadAsync();
    }

    /// <summary>当前页记录。</summary>
    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];

    /// <summary>可选的每页条数。</summary>
    public IReadOnlyList<int> PageSizes { get; } = [20, 50, 100];

    /// <summary>状态筛选项（供界面绑定）。</summary>
    public static IReadOnlyList<OutcomeFilter> FilterOptions => Filters;

    /// <summary>搜索关键字（标题 / UP 主 / 路径 / BV 号）。</summary>
    [ObservableProperty]
    public partial string? SearchText { get; set; }

    /// <summary>当前筛选。</summary>
    [ObservableProperty]
    public partial OutcomeFilter SelectedFilter { get; set; } = Filters[0];

    /// <summary>每页条数。</summary>
    [ObservableProperty]
    public partial int PageSize { get; set; } = 50;

    /// <summary>当前页码。</summary>
    [ObservableProperty]
    public partial int Page { get; set; } = 1;

    /// <summary>总页数。</summary>
    [ObservableProperty]
    public partial int TotalPages { get; set; } = 1;

    /// <summary>是否正在加载。</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>统计文案。</summary>
    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    /// <summary>分页文案。</summary>
    [ObservableProperty]
    public partial string PageText { get; set; } = "第 1 / 1 页";

    /// <summary>操作结果或错误提示。</summary>
    [ObservableProperty]
    public partial string? StatusText { get; set; }

    /// <summary>是否有提示。</summary>
    [ObservableProperty]
    public partial bool HasStatus { get; set; }

    /// <summary>是否有记录。</summary>
    [ObservableProperty]
    public partial bool HasItems { get; set; }

    /// <summary>是否有上一页。</summary>
    [ObservableProperty]
    public partial bool CanGoPrevious { get; set; }

    /// <summary>是否有下一页。</summary>
    [ObservableProperty]
    public partial bool CanGoNext { get; set; }

    /// <summary>重新载入第一页（搜索条件变化后也用它）。</summary>
    [RelayCommand]
    private async Task SearchAsync()
    {
        Page = 1;
        await LoadAsync().ConfigureAwait(true);
    }

    /// <summary>上一页。</summary>
    [RelayCommand]
    private async Task PreviousPageAsync()
    {
        if (!CanGoPrevious)
        {
            return;
        }

        Page--;
        await LoadAsync().ConfigureAwait(true);
    }

    /// <summary>下一页。</summary>
    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (!CanGoNext)
        {
            return;
        }

        Page++;
        await LoadAsync().ConfigureAwait(true);
    }

    private void OpenFolder(HistoryItemViewModel item)
    {
        if (item.Entry.FilePath is not { Length: > 0 } path)
        {
            SetStatus("这条记录没有文件路径，可能下载失败或被取消。");
            return;
        }

        var directory = Path.GetDirectoryName(path);

        if (string.IsNullOrEmpty(directory))
        {
            SetStatus("无法解析文件所在目录。");
            return;
        }

        _shell.OpenDirectory(directory);
        SetStatus($"已打开：{directory}");
    }

    private void DeleteRecord(HistoryItemViewModel item) => _ = DeleteAsync(item, deleteFile: false);

    private async Task DeleteAsync(HistoryItemViewModel item, bool deleteFile)
    {
        try
        {
            var deleted = await _repository.DeleteAsync(item.Id, deleteFile).ConfigureAwait(true);

            if (deleted)
            {
                // 删掉当前页最后一行时退回上一页，其余情况重载当前页（顺带刷新统计数字）。
                if (Items.Count == 1 && Page > 1)
                {
                    Page--;
                }

                await LoadAsync().ConfigureAwait(true);
            }

            SetStatus(deleted
                ? deleteFile ? "记录与文件已删除。" : "记录已删除（文件保留）。"
                : "记录不存在，可能已被删除。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "删除历史记录失败：{Id}", item.Id);
            SetStatus("删除失败：" + ex.Message);
        }
    }

    private void RequestDeleteWithFile(HistoryItemViewModel item)
    {
        foreach (var row in Items)
        {
            row.IsPendingDelete = ReferenceEquals(row, item);
        }

        SetStatus(item.FileExists
            ? $"再次点击「确认删除文件」将永久删除：{item.Entry.FilePath}"
            : "文件已不在磁盘上，确认后只删除记录。");
    }

    private void CancelDeleteWithFile(HistoryItemViewModel item)
    {
        item.IsPendingDelete = false;
        SetStatus("已取消删除。");
    }

    private Task ConfirmDeleteWithFileAsync(HistoryItemViewModel item)
    {
        item.IsPendingDelete = false;
        return DeleteAsync(item, deleteFile: true);
    }

    private void Redownload(HistoryItemViewModel item)
    {
        if (!BiliVideoId.TryParse(item.Entry.VideoId, out var id) || id is null)
        {
            SetStatus("记录里的视频标识无法解析，无法重新下载。");
            return;
        }

        var directory = item.Entry.FilePath is { Length: > 0 } path ? Path.GetDirectoryName(path) : null;

        if (string.IsNullOrWhiteSpace(directory))
        {
            SetStatus("记录里没有可用的下载目录，请到设置页确认后再试。");
            return;
        }

        var page = item.Entry.PageIndex > 1 ? item.Entry.PageIndex : (int?)null;

        var container = Enum.TryParse<OutputContainer>(item.Entry.Container, true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed : OutputContainer.Mp4;
        var audio = container is OutputContainer.Mp3 or OutputContainer.M4a;
        var spec = new DownloadSpec(
            Reference: new VideoReference(id, page),
            Title: item.Entry.Title,
            PageIndex: page,
            PartTitle: item.Entry.PartTitle,
            Quality: new QualityOption
            {
                // 历史只留了展示文本，没有原始格式 ID；重新下载交给 yt-dlp 自己挑最佳画质。
                Label = item.Entry.QualityLabel ?? "最佳画质",
                Selector = audio ? "ba/b" : "bv*+ba/b",
                IsAudioOnly = audio,
            },
            Container: container,
            OutputDirectory: directory,
            IsMultiPart: page is not null)
        {
            UploaderName = item.Entry.UploaderName,
        };

        var result = _queue.TryEnqueue(spec);
        SetStatus(result.Error ?? $"已重新加入队列：{spec.DisplayName}");
    }

    partial void OnSelectedFilterChanged(OutcomeFilter value)
    {
        Page = 1;
        _ = LoadAsync();
    }

    partial void OnPageSizeChanged(int value)
    {
        Page = 1;
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        IsLoading = true;

        try
        {
            var result = await _repository
                .QueryAsync(new HistoryQuery(SearchText, SelectedFilter.Outcome, Page, PageSize))
                .ConfigureAwait(true);

            var summary = await _repository.GetSummaryAsync().ConfigureAwait(true);

            ApplyResult(result);

            SummaryText =
                $"共 {summary.Total} 条：已完成 {summary.Completed} · 失败 {summary.Failed} · " +
                $"已取消 {summary.Canceled} · 已中断 {summary.Interrupted} · 累计 {FormatBytes(summary.CompletedBytes)}";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "载入下载历史失败。");
            SetStatus("载入历史失败：" + ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyResult(PagedResult<DownloadHistoryEntry> result)
    {
        Items.Clear();

        foreach (var entry in result.Items)
        {
            Items.Add(new HistoryItemViewModel(entry, _rowActions));
        }

        HasItems = Items.Count > 0;
        TotalPages = result.TotalPages;
        Page = result.Page;
        CanGoPrevious = result.HasPrevious;
        CanGoNext = result.HasNext;
        PageText = $"第 {Page} / {TotalPages} 页 · 本页 {Items.Count} 条";
    }

    private static string FormatBytes(long bytes)
        => bytes >= 1024L * 1024 * 1024
            ? $"{bytes / 1024.0 / 1024 / 1024:F2} GB"
            : $"{bytes / 1024.0 / 1024:F1} MB";

    private void SetStatus(string message)
    {
        StatusText = message;
        HasStatus = true;
    }

    /// <summary>状态筛选项。</summary>
    /// <param name="Label">展示文本。</param>
    /// <param name="Outcome">对应结果；为空表示全部。</param>
    public sealed record OutcomeFilter(string Label, DownloadOutcome? Outcome)
    {
        /// <inheritdoc />
        public override string ToString() => Label;
    }
}
