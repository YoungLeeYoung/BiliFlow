namespace BiliFlow.App.ViewModels;

/// <summary>下载队列页（M3 接入调度器与进度）。</summary>
public sealed class QueueViewModel : PageViewModel
{
    /// <summary>创建页面。</summary>
    public QueueViewModel()
        : base(
            "下载队列",
            "下载队列尚未接入。后续版本会在这里显示每个任务的实时进度、速度与剩余时间，并提供并发上限、取消与失败重试。")
    {
    }
}
