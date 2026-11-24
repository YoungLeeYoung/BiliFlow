using BiliFlow.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliFlow.App.ViewModels;

/// <summary>历史行可执行的动作集合，由页面注入，避免模板里做父级 DataContext 查找。</summary>
/// <param name="OpenFolder">打开所在文件夹。</param>
/// <param name="Redownload">重新下载。</param>
/// <param name="Delete">删除记录（保留文件）。</param>
/// <param name="RequestDeleteWithFile">请求删除记录并删文件（进入二次确认）。</param>
/// <param name="CancelDeleteWithFile">取消二次确认。</param>
/// <param name="ConfirmDeleteWithFile">确认删除记录并删文件。</param>
public sealed record HistoryRowActions(
    Action<HistoryItemViewModel> OpenFolder,
    Action<HistoryItemViewModel> Redownload,
    Action<HistoryItemViewModel> Delete,
    Action<HistoryItemViewModel> RequestDeleteWithFile,
    Action<HistoryItemViewModel> CancelDeleteWithFile,
    Func<HistoryItemViewModel, Task> ConfirmDeleteWithFile);

/// <summary>历史列表的一行。</summary>
public partial class HistoryItemViewModel : ObservableObject
{
    private readonly HistoryRowActions _actions;

    /// <summary>由记录创建行。</summary>
    /// <param name="entry">历史记录。</param>
    /// <param name="actions">行内动作。</param>
    public HistoryItemViewModel(DownloadHistoryEntry entry, HistoryRowActions actions)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(actions);

        Entry = entry;
        _actions = actions;
        Refresh(entry);
    }

    /// <summary>原始记录。</summary>
    public DownloadHistoryEntry Entry { get; private set; }

    /// <summary>记录 ID。</summary>
    public Guid Id => Entry.Id;

    /// <summary>展示名（多 P 带序号）。</summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    /// <summary>UP 主 / 清晰度 / 容器 / 尝试次数。</summary>
    [ObservableProperty]
    public partial string Subtitle { get; set; } = string.Empty;

    /// <summary>结果文案。</summary>
    [ObservableProperty]
    public partial string OutcomeText { get; set; } = string.Empty;

    /// <summary>完成时间文本。</summary>
    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    /// <summary>体积文本。</summary>
    [ObservableProperty]
    public partial string SizeText { get; set; } = "—";

    /// <summary>失败原因。</summary>
    [ObservableProperty]
    public partial string? FailureText { get; set; }

    /// <summary>是否有失败原因。</summary>
    [ObservableProperty]
    public partial bool HasFailure { get; set; }

    /// <summary>文件是否还在磁盘上。</summary>
    [ObservableProperty]
    public partial bool FileExists { get; set; }

    /// <summary>是否处于"等待确认删除文件"状态。</summary>
    [ObservableProperty]
    public partial bool IsPendingDelete { get; set; }

    /// <summary>根据记录刷新展示字段。</summary>
    public void Refresh(DownloadHistoryEntry entry)
    {
        Entry = entry;
        DisplayName = entry.DisplayName;

        Subtitle = string.Join(
            " · ",
            new[]
            {
                entry.UploaderName,
                entry.QualityLabel,
                entry.Container.ToUpperInvariant(),
                entry.AttemptCount > 1 ? $"尝试 {entry.AttemptCount} 次" : null,
            }.Where(part => !string.IsNullOrWhiteSpace(part)));

        OutcomeText = entry.OutcomeText;
        TimeText = (entry.CompletedAt ?? entry.CreatedAt)
            .LocalDateTime
            .ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        SizeText = entry.SizeText;
        FailureText = entry.FailureMessage ?? entry.FailureCode;
        HasFailure = !string.IsNullOrWhiteSpace(FailureText);
        FileExists = entry.FileExists;
    }

    /// <summary>打开所在文件夹。</summary>
    [RelayCommand]
    private void OpenFolder() => _actions.OpenFolder(this);

    /// <summary>重新下载。</summary>
    [RelayCommand]
    private void Redownload() => _actions.Redownload(this);

    /// <summary>删除记录（保留文件）。</summary>
    [RelayCommand]
    private void Delete() => _actions.Delete(this);

    /// <summary>请求删除记录并删文件（进入二次确认）。</summary>
    [RelayCommand]
    private void RequestDeleteWithFile() => _actions.RequestDeleteWithFile(this);

    /// <summary>取消二次确认。</summary>
    [RelayCommand]
    private void CancelDeleteWithFile() => _actions.CancelDeleteWithFile(this);

    /// <summary>确认删除记录并删文件。</summary>
    [RelayCommand]
    private Task ConfirmDeleteWithFileAsync() => _actions.ConfirmDeleteWithFile(this);
}
