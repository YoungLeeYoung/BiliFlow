using Avalonia.Controls;
using BiliFlow.App.ViewModels;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.App;

public sealed class MainWindowViewModelTests
{
    private static readonly string[] ExpectedNavTitles = ["新建下载", "下载管理", "设置"];

    [Fact]
    public void Constructor_RegistersThreePagesAndSelectsProbePage()
    {
        var viewModel = CreateViewModel();

        viewModel.NavItems.Count.ShouldBe(3);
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

    [Fact]
    public async Task MissingCookiesCannotBeEnabled()
    {
        var settings = new InMemorySettingsService();
        var vm = new SettingsViewModel(settings) { CookiesEnabled = true };
        await vm.SaveCommand.ExecuteAsync(null);
        settings.Current.CookiesEnabled.ShouldBeFalse();
        vm.StatusMessage.ShouldNotBeNull().ShouldContain("Cookies");
    }

    [Fact]
    public async Task PreferencesRoundTripWithoutImportingExecutableOrCookiesPaths()
    {
        var source = new SettingsViewModel(new InMemorySettingsService())
        {
            DownloadDirectory = @"D:\Videos",
            CookiesEnabled = true,
            CookiesFilePath = "secret.txt",
            YtDlpPath = "secret.exe",
            Theme = 2,
            Preset = 3,
        };
        using var stream = new MemoryStream();
        await source.ExportAsync(stream);
        System.Text.Encoding.UTF8.GetString(stream.ToArray()).ShouldNotContain("secret");
        stream.Position = 0;
        var target = new SettingsViewModel(new InMemorySettingsService());
        await target.ImportAsync(stream);
        target.DownloadDirectory.ShouldBe(source.DownloadDirectory);
        target.Preset.ShouldBe(3);
        target.Theme.ShouldBe(2);
        target.CookiesEnabled.ShouldBeFalse();
        target.YtDlpPath.ShouldBeNull();
    }

    [Fact]
    public void WelcomeCanBeDismissedOrOpenSettings()
    {
        var vm = CreateViewModel();
        vm.ShowWelcome = true;
        vm.DismissWelcomeCommand.Execute(null);
        vm.ShowWelcome.ShouldBeFalse();
        vm.CurrentPage.ShouldBeOfType<ProbeViewModel>();
        vm.ShowWelcome = true;
        vm.ConfigureToolsCommand.Execute(null);
        vm.ShowWelcome.ShouldBeFalse();
        vm.CurrentPage.ShouldBeSameAs(vm.Settings);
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
            new SettingsViewModel(new InMemorySettingsService()));
}
