using CommunityToolkit.Mvvm.ComponentModel;

namespace BiliFlow.App.ViewModels;

/// <summary>主窗口：左侧导航 + 右侧内容。</summary>
public partial class MainWindowViewModel : ViewModelBase
{
    /// <summary>创建主窗口 ViewModel，并默认选中第一个页面。</summary>
    public MainWindowViewModel(
        ProbeViewModel probe,
        QueueViewModel queue,
        HistoryViewModel history,
        SettingsViewModel settings,
        ToolchainViewModel toolchain)
    {
        NavItems =
        [
            new NavItemViewModel("视频探测", probe),
            new NavItemViewModel("下载队列", queue),
            new NavItemViewModel("下载历史", history),
            new NavItemViewModel("设置", settings),
            new NavItemViewModel("依赖", toolchain),
        ];

        SelectedNav = NavItems[0];
    }

    /// <summary>导航项集合（顺序即界面顺序）。</summary>
    public IReadOnlyList<NavItemViewModel> NavItems { get; }

    /// <summary>当前选中的导航项。</summary>
    [ObservableProperty]
    public partial NavItemViewModel? SelectedNav { get; set; }

    /// <summary>右侧内容区承载的页面。</summary>
    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    partial void OnSelectedNavChanged(NavItemViewModel? value) => CurrentPage = value?.Page;
}
