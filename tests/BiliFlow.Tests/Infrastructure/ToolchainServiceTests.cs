using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using BiliFlow.Infrastructure.Toolchain;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

public sealed class ToolchainServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "biliflow-toolchain", Guid.NewGuid().ToString("N"));

    public ToolchainServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // 清理失败不影响测试结论。
        }
    }

    [Fact]
    public async Task DetectAsync_WhenNothingInstalled_ReportsActionableProblemAndRunsNoProcess()
    {
        var runner = FakeProcessRunner.Returning(string.Empty);

        var status = await CreateService(runner, new FakeExecutableSearchPaths()).DetectAsync();

        status.YtDlp.IsAvailable.ShouldBeFalse();
        status.Ffmpeg.IsAvailable.ShouldBeFalse();
        status.CanProbe.ShouldBeFalse();
        status.YtDlp.Problem.ShouldNotBeNull();
        status.YtDlp.Problem!.ShouldContain("yt-dlp");
        status.Ffmpeg.Problem.ShouldNotBeNull();
        status.Ffmpeg.Problem!.ShouldContain("FFmpeg");
        runner.Requests.ShouldBeEmpty("未找到可执行文件时不应启动任何进程");
    }

    [Fact]
    public async Task DetectAsync_UsesToolsDirectoryAndParsesYtDlpVersion()
    {
        var paths = new TestAppPaths(_root);
        Directory.CreateDirectory(paths.ToolsDirectory);
        var executable = Path.Combine(paths.ToolsDirectory, "yt-dlp.exe");
        await File.WriteAllTextAsync(executable, "stub");

        var runner = FakeProcessRunner.Returning("2026.11.18\n");

        var status = await CreateService(runner, new FakeExecutableSearchPaths(), paths).DetectAsync();

        status.YtDlp.IsAvailable.ShouldBeTrue();
        status.YtDlp.ExecutablePath.ShouldBe(executable);
        status.YtDlp.Version.ShouldBe("2026.11.18");
        runner.Requests.Count.ShouldBe(1);
        runner.Requests[0].Arguments.ShouldContain("--version");
        runner.Requests[0].Arguments.ShouldContain("--ignore-config");
    }

    [Fact]
    public async Task DetectAsync_ConfiguredPathWinsOverToolsDirectory()
    {
        var paths = new TestAppPaths(_root);
        Directory.CreateDirectory(paths.ToolsDirectory);
        var bundled = Path.Combine(paths.ToolsDirectory, "yt-dlp.exe");
        await File.WriteAllTextAsync(bundled, "stub");

        var custom = Path.Combine(_root, "custom", "yt-dlp.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(custom)!);
        await File.WriteAllTextAsync(custom, "stub");

        var settings = new InMemorySettingsService(new AppSettings { YtDlpPath = custom });
        var status = await CreateService(FakeProcessRunner.Returning("1.0.0"), new FakeExecutableSearchPaths(), paths, settings)
            .DetectAsync();

        status.YtDlp.ExecutablePath.ShouldBe(custom);
    }

    [Fact]
    public async Task DetectAsync_FallsBackToSearchDirectories()
    {
        var searchDirectory = Path.Combine(_root, "search");
        Directory.CreateDirectory(searchDirectory);
        var executable = Path.Combine(searchDirectory, "ffmpeg.exe");
        await File.WriteAllTextAsync(executable, "stub");

        var settings = new InMemorySettingsService(new AppSettings { YtDlpPath = null });
        var status = await CreateService(
                FakeProcessRunner.Returning("ffmpeg version 7.0.2-full_build-www.gyan.dev Copyright (c) 2000-2024\nbuilt with gcc"),
                new FakeExecutableSearchPaths(searchDirectory),
                new TestAppPaths(_root),
                settings)
            .DetectAsync();

        status.Ffmpeg.IsAvailable.ShouldBeTrue();
        status.Ffmpeg.ExecutablePath.ShouldBe(executable);
        status.Ffmpeg.Version.ShouldBe("7.0.2-full_build-www.gyan.dev", customMessage: "应只取版本号，不带后面的描述");
    }

    [Fact]
    public async Task DetectAsync_WhenVersionCommandFails_ReportsProblemWithToolOutput()
    {
        var paths = new TestAppPaths(_root);
        Directory.CreateDirectory(paths.ToolsDirectory);
        await File.WriteAllTextAsync(Path.Combine(paths.ToolsDirectory, "yt-dlp.exe"), "stub");

        var runner = new FakeProcessRunner(_ => new ProcessResult(1, string.Empty, "ERROR: 无法初始化", false, TimeSpan.FromMilliseconds(5)));

        var status = await CreateService(runner, new FakeExecutableSearchPaths(), paths).DetectAsync();

        status.YtDlp.IsAvailable.ShouldBeFalse();
        status.YtDlp.Problem.ShouldNotBeNull();
        status.YtDlp.Problem.ShouldContain("无法初始化");
    }

    [Fact]
    public async Task DetectAsync_WhenRunnerThrows_ReportsProblemInsteadOfPropagating()
    {
        var paths = new TestAppPaths(_root);
        Directory.CreateDirectory(paths.ToolsDirectory);
        await File.WriteAllTextAsync(Path.Combine(paths.ToolsDirectory, "yt-dlp.exe"), "stub");

        var runner = new FakeProcessRunner(_ => throw new ProcessException(
            ProcessFailureKind.StartFailed,
            "启动进程失败：权限不足",
            "yt-dlp.exe"));

        var status = await CreateService(runner, new FakeExecutableSearchPaths(), paths).DetectAsync();

        status.YtDlp.IsAvailable.ShouldBeFalse();
        status.YtDlp.Problem.ShouldBe("启动进程失败：权限不足");
    }

    [Fact]
    public async Task DetectAsync_RemembersLastKnownStatus()
    {
        var service = CreateService(FakeProcessRunner.Returning("2026.11.18"), new FakeExecutableSearchPaths());
        service.LastKnown.ShouldBeNull();

        var status = await service.DetectAsync();

        service.LastKnown.ShouldBeSameAs(status);
        status.CheckedAt.ShouldBeGreaterThan(DateTimeOffset.Now.AddMinutes(-1));
    }

    [Fact]
    public void ToolInfo_StatusTextIsReadableInBothStates()
    {
        var available = new ToolInfo(ExternalToolKind.YtDlp, @"C:\tools\yt-dlp.exe", "2026.11.18", null);
        var missing = new ToolInfo(ExternalToolKind.Ffmpeg, null, null, "未找到 FFmpeg。");

        available.IsAvailable.ShouldBeTrue();
        available.StatusText.ShouldContain("yt-dlp");
        available.StatusText.ShouldContain("2026.11.18");

        missing.IsAvailable.ShouldBeFalse();
        missing.StatusText.ShouldContain("未找到");
    }

    private ToolchainService CreateService(
        FakeProcessRunner runner,
        FakeExecutableSearchPaths searchPaths,
        TestAppPaths? paths = null,
        InMemorySettingsService? settings = null)
        => new(
            runner,
            paths ?? new TestAppPaths(_root),
            settings ?? new InMemorySettingsService(),
            searchPaths,
            NullLogger<ToolchainService>.Instance);
}
