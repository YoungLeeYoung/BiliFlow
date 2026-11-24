using Avalonia.Controls;
using BiliFlow.App.ViewModels;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.App;

public sealed class MainWindowViewModelTests
{
    private static readonly string[] ExpectedNavTitles = ["视频探测", "下载队列", "下载历史", "设置", "依赖"];

    [Fact]
    public void Constructor_RegistersFivePagesAndSelectsProbePage()
    {
        var viewModel = CreateViewModel();

        viewModel.NavItems.Count.ShouldBe(5);
        viewModel.NavItems.Select(item => item.Title).ShouldBe(ExpectedNavTitles);
        viewModel.CurrentPage.ShouldBeOfType<ProbeViewModel>();
    }

    [Fact]
    public void SelectingNavItem_SwitchesCurrentPage()
    {
        var viewModel = CreateViewModel();

        foreach (var item in viewModel.NavItems)
        {
            viewModel.SelectedNav = item;

            viewModel.CurrentPage.ShouldBeSameAs(item.Page);
        }
    }

    [Fact]
    public void EveryPageViewModel_HasMatchingViewType()
    {
        var viewModel = CreateViewModel();

        foreach (var item in viewModel.NavItems)
        {
            var viewModelType = item.Page.GetType();
            var viewName = viewModelType.FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
            var viewType = viewModelType.Assembly.GetType(viewName, throwOnError: false);

            viewType.ShouldNotBeNull($"{viewModelType.Name} 缺少按命名约定对应的视图 {viewName}");
            typeof(Control).IsAssignableFrom(viewType).ShouldBeTrue($"{viewName} 必须是 Control 派生类型");
        }
    }

    [Fact]
    public void SettingsPage_SubmitsEditedValues()
    {
        var settings = new InMemorySettingsService();
        var viewModel = new SettingsViewModel(settings)
        {
            DownloadDirectory = @"D:\Videos\BiliFlow-Test",
            MaxConcurrentDownloads = 3,
        };

        viewModel.SaveCommand.Execute(null);

        settings.Current.DownloadDirectory.ShouldBe(@"D:\Videos\BiliFlow-Test");
        settings.Current.MaxConcurrentDownloads.ShouldBe(3);
        viewModel.HasStatus.ShouldBeTrue();
    }

    private static MainWindowViewModel CreateViewModel()
        => new(
            new ProbeViewModel(
                new FakeVideoMetadataProvider(),
                new FakeCoverImageLoader(),
                new InMemorySettingsService(),
                new TestAppPaths(Path.Combine(Path.GetTempPath(), "biliflow-tests")),
                new FakeDownloadQueue(),
                TestDownloads.CreateViewModel(),
                NullLogger<ProbeViewModel>.Instance),
            new QueueViewModel(new FakeDownloadQueue(), NullLogger<QueueViewModel>.Instance),
            new HistoryViewModel(new FakeHistoryRepository(), new FakeDownloadQueue(), new FakeShellLauncher(), NullLogger<HistoryViewModel>.Instance),
            new SettingsViewModel(new InMemorySettingsService()),
            new ToolchainViewModel());
}
