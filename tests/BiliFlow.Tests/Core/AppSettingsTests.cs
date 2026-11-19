using BiliFlow.Core.Models;
using Shouldly;

namespace BiliFlow.Tests.Core;

public sealed class AppSettingsTests
{
    private const string Fallback = @"C:\fallback\downloads";

    [Fact]
    public void Normalized_FillsMissingDownloadDirectoryWithFallback()
    {
        var settings = new AppSettings().Normalized(Fallback);

        settings.DownloadDirectory.ShouldBe(Fallback);
        settings.MaxConcurrentDownloads.ShouldBe(2);
        settings.SchemaVersion.ShouldBe(AppSettings.CurrentSchemaVersion);
    }

    [Theory]
    [InlineData(0, AppSettings.MinConcurrency)]
    [InlineData(-5, AppSettings.MinConcurrency)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(8, AppSettings.MaxConcurrency)]
    [InlineData(99, AppSettings.MaxConcurrency)]
    public void Normalized_ClampsConcurrency(int input, int expected)
    {
        var settings = new AppSettings { MaxConcurrentDownloads = input }.Normalized(Fallback);

        settings.MaxConcurrentDownloads.ShouldBe(expected);
    }

    [Fact]
    public void Normalized_TrimsDirectoryAndBlankCookiesPath()
    {
        var settings = new AppSettings
        {
            DownloadDirectory = "  D:\\Videos\\BiliFlow  ",
            CookiesFilePath = "   ",
            SchemaVersion = 0,
        }.Normalized(Fallback);

        settings.DownloadDirectory.ShouldBe(@"D:\Videos\BiliFlow");
        settings.CookiesFilePath.ShouldBeNull();
        settings.SchemaVersion.ShouldBe(AppSettings.CurrentSchemaVersion);
    }

    [Fact]
    public void Normalized_TrimsToolPathsAndBlanksEmptyOnes()
    {
        var settings = new AppSettings
        {
            YtDlpPath = "  C:\\tools\\yt-dlp.exe  ",
            FfmpegPath = "   ",
        }.Normalized(Fallback);

        settings.YtDlpPath.ShouldBe(@"C:\tools\yt-dlp.exe");
        settings.FfmpegPath.ShouldBeNull();
    }
}
