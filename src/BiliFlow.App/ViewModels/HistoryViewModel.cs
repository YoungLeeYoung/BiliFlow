namespace BiliFlow.App.ViewModels;

/// <summary>下载历史页（M4 接入 SQLite 仓储）。</summary>
public sealed class HistoryViewModel : PageViewModel
{
    /// <summary>创建页面。</summary>
    public HistoryViewModel()
        : base(
            "下载历史",
            "下载历史尚未接入。后续版本会在这里按时间与状态检索记录，并支持打开所在文件夹、删除记录与重新下载。")
    {
    }
}
