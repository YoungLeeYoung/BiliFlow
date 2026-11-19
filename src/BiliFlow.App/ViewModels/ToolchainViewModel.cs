namespace BiliFlow.App.ViewModels;

/// <summary>依赖检测页（M1 接入 yt-dlp / FFmpeg 探测）。</summary>
public sealed class ToolchainViewModel : PageViewModel
{
    /// <summary>创建页面。</summary>
    public ToolchainViewModel()
        : base(
            "依赖",
            "这里将检测 yt-dlp 与 FFmpeg 的路径、版本与可用性，并在缺失时给出安装指引。检测逻辑将在下一个里程碑接入。")
    {
    }
}
