namespace BiliFlow.App.ViewModels;

public sealed class DownloadsViewModel(QueueViewModel queue, HistoryViewModel history) : ViewModelBase
{
    public QueueViewModel Queue { get; } = queue;
    public HistoryViewModel History { get; } = history;
}
