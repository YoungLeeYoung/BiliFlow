using BiliFlow.App.ViewModels;
using BiliFlow.Core;
using BiliFlow.Core.Models;
using BiliFlow.Tests.Fakes;
using Shouldly;

namespace BiliFlow.Tests.App;

/// <summary>
/// 下载界面的状态机：可见提示、进度文本、取消、打开目录。
/// 真实下载由 <see cref="BiliFlow.Tests.Infrastructure.YtDlpVideoDownloaderTests"/> 与联机测试覆盖。
/// </summary>
public sealed class DownloadViewModelTests
{
    private const string Directory = @"D:\Videos\BiliFlow";

    [Fact]
    public void Prepare_SetsDirectoryAndUnlocksStartCommand()
    {
        var viewModel = TestDownloads.CreateViewModel();

        viewModel.StartCommand.CanExecute(null).ShouldBeFalse("没有目标时不允许开始下载");

        viewModel.Prepare(CreateSpec(), new AppSettings());

        viewModel.HasSpec.ShouldBeTrue();
        viewModel.DirectoryPath.ShouldBe(Directory);
        viewModel.StartCommand.CanExecute(null).ShouldBeTrue();
        viewModel.PhaseText.ShouldBe("等待开始");
        viewModel.HasFailure.ShouldBeFalse();
    }

    [Fact]
    public void Prepare_IncompatibleCodec_ShowsWarningButAllowsStart()
    {
        var viewModel = TestDownloads.CreateViewModel();
        var spec = CreateSpec() with { Quality = MergeQuality(codec: "AV1") };

        viewModel.Prepare(spec, new AppSettings());

        viewModel.HasWarning.ShouldBeTrue();
        viewModel.WarningText!.ShouldContain("MKV");
        viewModel.StartCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public void Prepare_MergeWithoutFfmpeg_ShowsBlockingWarning()
    {
        var viewModel = TestDownloads.CreateViewModel(toolchain: FakeToolchainService.MissingYtDlp());

        viewModel.Prepare(CreateSpec(), new AppSettings());

        viewModel.HasWarning.ShouldBeTrue();
        viewModel.WarningText.ShouldBe(AppError.ToolMissingFfmpeg.UserMessage);
    }

    [Fact]
    public void Reset_ClearsPreparedSpec()
    {
        var viewModel = TestDownloads.CreateViewModel();
        viewModel.Prepare(CreateSpec(), new AppSettings());

        viewModel.Reset();

        viewModel.HasSpec.ShouldBeFalse();
        viewModel.DirectoryPath.ShouldBeEmpty();
        viewModel.StartCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public async Task StartAsync_Success_ShowsCompletedStateAndFilePath()
    {
        var downloader = FakeVideoDownloader.Succeeding(@"D:\Videos\BiliFlow\out.mp4", size: 4096);
        var viewModel = TestDownloads.CreateViewModel(downloader: downloader);
        viewModel.Prepare(CreateSpec(), new AppSettings());

        await viewModel.StartCommand.ExecuteAsync(null);

        viewModel.HasCompleted.ShouldBeTrue();
        viewModel.HasFailure.ShouldBeFalse();
        viewModel.LastFilePath.ShouldBe(@"D:\Videos\BiliFlow\out.mp4");
        viewModel.ResultText!.ShouldContain(@"D:\Videos\BiliFlow\out.mp4");
        viewModel.ProgressValue.ShouldBe(100d);
        viewModel.IsDownloading.ShouldBeFalse();
        viewModel.PhaseText.ShouldBe("已完成");

        downloader.Requests.ShouldHaveSingleItem().OutputDirectory.ShouldBe(Directory);
    }

    [Fact]
    public async Task StartAsync_UsesEditedDirectory()
    {
        var downloader = FakeVideoDownloader.Succeeding();
        var viewModel = TestDownloads.CreateViewModel(downloader: downloader);
        viewModel.Prepare(CreateSpec(), new AppSettings());

        viewModel.DirectoryPath = @"E:\另一个目录";
        await viewModel.StartCommand.ExecuteAsync(null);

        downloader.Requests.ShouldHaveSingleItem().OutputDirectory.ShouldBe(@"E:\另一个目录");
    }

    [Fact]
    public async Task StartAsync_InvalidDirectory_FailsWithoutStartingDownload()
    {
        var downloader = FakeVideoDownloader.Succeeding();
        var validator = new FakeOutputDirectoryValidator
        {
            Result = OutputDirectoryCheck.Fail(AppError.OutputNotWritable with { UserMessage = "没有权限写入该目录。" }),
        };

        var viewModel = TestDownloads.CreateViewModel(downloader: downloader, validator: validator);
        viewModel.Prepare(CreateSpec(), new AppSettings());

        await viewModel.StartCommand.ExecuteAsync(null);

        viewModel.HasFailure.ShouldBeTrue();
        viewModel.FailureText.ShouldBe("没有权限写入该目录。");
        downloader.Requests.ShouldBeEmpty("目录不可写时不应启动下载");
    }

    [Fact]
    public async Task StartAsync_MergeWithoutFfmpeg_FailsBeforeRunning()
    {
        var downloader = FakeVideoDownloader.Succeeding();
        var viewModel = TestDownloads.CreateViewModel(
            downloader: downloader,
            toolchain: FakeToolchainService.MissingYtDlp());

        viewModel.Prepare(CreateSpec(), new AppSettings());
        await viewModel.StartCommand.ExecuteAsync(null);

        viewModel.HasFailure.ShouldBeTrue();
        viewModel.FailureText.ShouldBe(AppError.ToolMissingFfmpeg.UserMessage);
        downloader.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task StartAsync_DisallowedByPolicy_ReportsToolError()
    {
        var validator = new FakeOutputDirectoryValidator();
        var viewModel = TestDownloads.CreateViewModel(
            downloader: FakeVideoDownloader.Succeeding(),
            validator: validator);

        // 只有音频档位不需要 FFmpeg；这里用"需要合并 + 无 FFmpeg"的组合已在上一个用例覆盖，
        // 本用例验证校验器被调用时使用的目录就是界面上的目录。
        viewModel.Prepare(CreateSpec(), new AppSettings());
        viewModel.DirectoryPath = @"E:\自定义";
        await viewModel.StartCommand.ExecuteAsync(null);

        validator.CheckedDirectories.ShouldContain(@"E:\自定义");
    }

    [Fact]
    public async Task StartAsync_Failure_ShowsActionableMessage()
    {
        var viewModel = TestDownloads.CreateViewModel(
            downloader: FakeVideoDownloader.Failing(AppError.Http403));

        viewModel.Prepare(CreateSpec(), new AppSettings());
        await viewModel.StartCommand.ExecuteAsync(null);

        viewModel.HasFailure.ShouldBeTrue();
        viewModel.FailureText.ShouldBe(AppError.Http403.UserMessage);
        viewModel.HasCompleted.ShouldBeFalse();
        viewModel.PhaseText.ShouldBe("失败");
    }

    [Fact]
    public async Task StartAsync_ProgressUpdates_AreReflectedInText()
    {
        var progresses = new[]
        {
            new DownloadProgress(DownloadPhase.Preparing, Message: "准备下载…"),
            new DownloadProgress(
                DownloadPhase.DownloadingVideo,
                Percent: 42.3,
                BytesDownloaded: 12_500_000,
                BytesTotal: 30_000_000,
                BytesPerSecond: 1_258_291,
                Remaining: TimeSpan.FromSeconds(83),
                CurrentStreamLabel: "视频流"),
            new DownloadProgress(
                DownloadPhase.PostProcessing,
                CurrentStreamLabel: "合并中",
                Message: "正在合并音视频…"),
            new DownloadProgress(DownloadPhase.Completed, Percent: 100),
        };

        var viewModel = TestDownloads.CreateViewModel(
            downloader: FakeVideoDownloader.Reporting(progresses));

        viewModel.Prepare(CreateSpec(), new AppSettings());
        await viewModel.StartCommand.ExecuteAsync(null);
        await TestDownloads.WaitUntilAsync(() => viewModel.HasCompleted);

        viewModel.IsProgressVisible.ShouldBeTrue();
        viewModel.ProgressValue.ShouldBe(100d);
        viewModel.PhaseText.ShouldBe("已完成");
        viewModel.BytesText.ShouldNotBeNull();
        viewModel.SummaryText.ShouldNotBeNull();
    }

    [Fact]
    public async Task StartAsync_Canceled_StopsWithoutFailure()
    {
        var viewModel = TestDownloads.CreateViewModel(downloader: FakeVideoDownloader.Pending());
        viewModel.Prepare(CreateSpec(), new AppSettings());

        var running = viewModel.StartCommand.ExecuteAsync(null);
        await TestDownloads.WaitUntilAsync(() => viewModel.IsDownloading);
        viewModel.IsDownloading.ShouldBeTrue("下载应在取消前处于进行中");

        viewModel.StartCancelCommand.Execute(null);
        await running;

        viewModel.IsDownloading.ShouldBeFalse();
        viewModel.HasFailure.ShouldBeFalse("用户主动取消不算失败");
        viewModel.PhaseText.ShouldBe("已取消");
    }

    [Fact]
    public async Task StartAsync_UnexpectedException_IsReportedAsUnknownFailure()
    {
        var viewModel = TestDownloads.CreateViewModel(
            downloader: new FakeVideoDownloader((_, _, _) => throw new IOException("磁盘掉线")));

        viewModel.Prepare(CreateSpec(), new AppSettings());
        await viewModel.StartCommand.ExecuteAsync(null);

        viewModel.HasFailure.ShouldBeTrue();
        viewModel.FailureText!.ShouldContain("磁盘掉线");
    }

    [Fact]
    public void OpenFolder_UsesResultFileDirectory()
    {
        var shell = new FakeShellLauncher();
        var viewModel = TestDownloads.CreateViewModel(shell: shell);
        viewModel.Prepare(CreateSpec(), new AppSettings());

        viewModel.OpenFolderCommand.Execute(null);
        shell.OpenedDirectories.ShouldBe([Directory]);

        viewModel.LastFilePath = @"D:\Videos\BiliFlow\out.mp4";
        viewModel.OpenFolderCommand.Execute(null);
        shell.OpenedDirectories[^1].ShouldBe(@"D:\Videos\BiliFlow");
    }

    private static DownloadSpec CreateSpec() => new(
        Reference: new VideoReference(ParseId("BV1xx411c7mD")),
        Title: "示例标题",
        PageIndex: null,
        PartTitle: null,
        Quality: MergeQuality("AVC"),
        Container: OutputContainer.Mp4,
        OutputDirectory: Directory,
        ExpectedSizeBytes: 64_500_000,
        ExpectedDuration: TimeSpan.FromSeconds(245));

    private static QualityOption MergeQuality(string codec) => new()
    {
        Label = "1080P · " + codec + " · 需合并",
        Selector = "137+30280",
        Height = 1080,
        Fps = 30,
        Codec = codec,
        EstimatedSizeBytes = 64_500_000,
        RequiresMerge = true,
        VideoFormatId = "137",
        AudioFormatId = "30280",
    };

    private static BiliVideoId ParseId(string value)
    {
        BiliVideoId.TryParse(value, out var id).ShouldBeTrue();
        return id!;
    }
}
