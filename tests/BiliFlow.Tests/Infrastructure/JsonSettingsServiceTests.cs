using BiliFlow.Core.Models;
using BiliFlow.Infrastructure.Settings;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

public sealed class JsonSettingsServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "biliflow-tests",
        Guid.NewGuid().ToString("N"));

    public JsonSettingsServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论。
        }
    }

    [Fact]
    public async Task LoadAsync_WhenFileMissing_ReturnsNormalizedDefaults()
    {
        var paths = new TestAppPaths(_root);

        var settings = await CreateService(paths).LoadAsync();

        settings.SchemaVersion.ShouldBe(AppSettings.CurrentSchemaVersion);
        settings.MaxConcurrentDownloads.ShouldBe(2);
        settings.DownloadDirectory.ShouldBe(paths.DefaultDownloadDirectory);
        settings.DefaultContainer.ShouldBe(OutputContainer.Mp4);
    }

    [Fact]
    public async Task SaveThenLoad_RoundTripsValues()
    {
        var paths = new TestAppPaths(_root);
        var service = CreateService(paths);
        var directory = Path.Combine(_root, "downloads");

        await service.SaveAsync(new AppSettings
        {
            DownloadDirectory = directory,
            MaxConcurrentDownloads = 5,
            DefaultContainer = OutputContainer.Mkv,
            LogLevel = LogLevelMinimum.Warning,
            Theme = AppTheme.Dark,
            KeepPartialFiles = false,
        });

        File.Exists(paths.SettingsFile).ShouldBeTrue();

        var reloaded = await CreateService(paths).LoadAsync();

        reloaded.DownloadDirectory.ShouldBe(directory);
        reloaded.MaxConcurrentDownloads.ShouldBe(5);
        reloaded.DefaultContainer.ShouldBe(OutputContainer.Mkv);
        reloaded.LogLevel.ShouldBe(LogLevelMinimum.Warning);
        reloaded.Theme.ShouldBe(AppTheme.Dark);
        reloaded.KeepPartialFiles.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, AppSettings.MinConcurrency)]
    [InlineData(99, AppSettings.MaxConcurrency)]
    public async Task SaveAsync_ClampsConcurrency(int input, int expected)
    {
        var paths = new TestAppPaths(_root);
        var service = CreateService(paths);

        await service.SaveAsync(new AppSettings { MaxConcurrentDownloads = input });

        service.Current.MaxConcurrentDownloads.ShouldBe(expected);
        (await CreateService(paths).LoadAsync()).MaxConcurrentDownloads.ShouldBe(expected);
    }

    [Fact]
    public async Task LoadAsync_WhenFileCorrupted_QuarantinesFileAndFallsBack()
    {
        var paths = new TestAppPaths(_root);
        var directory = Path.GetDirectoryName(paths.SettingsFile)!;
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(paths.SettingsFile, "{ 这不是合法 JSON");

        var settings = await CreateService(paths).LoadAsync();

        settings.MaxConcurrentDownloads.ShouldBe(2);
        settings.DownloadDirectory.ShouldBe(paths.DefaultDownloadDirectory);

        Directory.GetFiles(directory, "settings.json.bad.*.json").ShouldNotBeEmpty();
        File.Exists(paths.SettingsFile).ShouldBeFalse();
    }

    [Fact]
    public async Task SaveAsync_RaisesChangedEventWithSavedValues()
    {
        var paths = new TestAppPaths(_root);
        var service = CreateService(paths);
        AppSettings? observed = null;
        service.Changed += (_, settings) => observed = settings;

        await service.SaveAsync(new AppSettings { MaxConcurrentDownloads = 3 });

        observed.ShouldNotBeNull();
        observed.MaxConcurrentDownloads.ShouldBe(3);
        service.Current.MaxConcurrentDownloads.ShouldBe(3);
    }

    [Fact]
    public async Task SaveAsync_OverwritesExistingFileWithoutLeavingTempFile()
    {
        var paths = new TestAppPaths(_root);
        var service = CreateService(paths);

        await service.SaveAsync(new AppSettings { MaxConcurrentDownloads = 2 });
        await service.SaveAsync(new AppSettings { MaxConcurrentDownloads = 4 });

        File.Exists(paths.SettingsFile + ".tmp").ShouldBeFalse();
        (await CreateService(paths).LoadAsync()).MaxConcurrentDownloads.ShouldBe(4);
    }

    private static JsonSettingsService CreateService(TestAppPaths paths)
        => new(paths, NullLogger<JsonSettingsService>.Instance);
}
