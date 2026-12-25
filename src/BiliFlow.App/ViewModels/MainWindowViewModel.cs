using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliFlow.App.ViewModels;

/// <summary>主窗口：左侧导航 + 右侧内容。</summary>
public partial class MainWindowViewModel : ViewModelBase
{
    /// <summary>创建主窗口 ViewModel，并默认选中第一个页面。</summary>
    public MainWindowViewModel(
        ProbeViewModel probe,
        QueueViewModel queue,
        HistoryViewModel history,
        SettingsViewModel settings)
    {
        Queue = queue;
        Settings = settings;
        NavItems =
        [
            new NavItemViewModel("新建下载", probe),
            new NavItemViewModel("下载管理", new DownloadsViewModel(queue, history)),
            new NavItemViewModel("设置", settings),
        ];

        SelectedNav = NavItems[queue.PausedCount > 0 ? 1 : 0];
    }

    public QueueViewModel Queue { get; }

    public SettingsViewModel Settings { get; }

    /// <summary>导航项集合（顺序即界面顺序）。</summary>
    public IReadOnlyList<NavItemViewModel> NavItems { get; }

    /// <summary>当前选中的导航项。</summary>
    [ObservableProperty]
    public partial NavItemViewModel? SelectedNav { get; set; }

    /// <summary>右侧内容区承载的页面。</summary>
    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial bool ShowWelcome { get; set; }

    [RelayCommand]
    private void ConfigureTools() => SelectedNav = NavItems.Single(item => item.Page == Settings);

    [RelayCommand]
    private void DismissWelcome() => ShowWelcome = false;

    partial void OnSelectedNavChanged(NavItemViewModel? value)
    {
        CurrentPage = value?.Page;
        ShowWelcome = false;
    }
}
