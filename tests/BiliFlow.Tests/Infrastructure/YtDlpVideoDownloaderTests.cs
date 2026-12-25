using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using BiliFlow.Infrastructure.Download;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>
/// 下载器用替身进程驱动：不启动真实 yt-dlp，但走完整的参数构建、进度解析、产物定位与错误归类路径。
/// </summary>
public sealed class YtDlpVideoDownloaderTests : IDisposable
{
    private readonly string _root;
    private readonly string _outputDirectory;
    private readonly TestAppPaths _paths;
    private readonly InMemorySettingsService _settings;

    public YtDlpVideoDownloaderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "biliflow-downloader-tests", Guid.NewGuid().ToString("N"));
        _outputDirectory = Path.Combine(_root, "outputs");
        Directory.CreateDirectory(_outputDirectory);

        _paths = new TestAppPaths(_root);
        _settings = new InMemorySettingsService();
    }

    [Fact]
    public async Task AudioExtractionCannotReportAnExistingVideoAsSuccess()
    {
        var old = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].mp4");
        await File.WriteAllTextAsync(old, "prior-download");
        var spec = CreateSpec() with { Container = OutputContainer.Mp3 };
        var result = await CreateDownloader(CreateRunner(old)).DownloadAsync(spec, null);
        result.Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task DownloadAsync_Success_UsesPathReportedByPrintToFile()
    {
        var expectedPath = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].mp4");
        await File.WriteAllTextAsync(expectedPath, "video-bytes");
        var runner = CreateRunner(writeResultFile: expectedPath);
        var progresses = new List<DownloadProgress>();

        var result = await CreateDownloader(runner).DownloadAsync(
            CreateSpec(),
            new DirectProgress(progresses.Add));

        result.Succeeded.ShouldBeTrue();
        result.FilePath.ShouldBe(expectedPath);
        result.FileSizeBytes.ShouldBe((long)"video-bytes".Length);
        result.Failure.ShouldBeNull();

        progresses.ShouldContain(progress => progress.Phase == DownloadPhase.Completed);
        progresses[^1].Percent.ShouldBe(100d);
    }

    [Fact]
    public async Task DownloadAsync_FallsBackToDirectoryScan_WhenResultFileMissing()
    {
        var expectedPath = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].mkv");
        await File.WriteAllTextAsync(expectedPath, "merged-bytes");
        var runner = CreateRunner(writeResultFile: null);

        var result = await CreateDownloader(runner).DownloadAsync(CreateSpec(), progress: null);

        result.Succeeded.ShouldBeTrue();
        result.FilePath.ShouldBe(expectedPath);
    }

    [Fact]
    public async Task DownloadAsync_NoOutputFile_ReportsUnknownFailure()
    {
        var runner = CreateRunner(writeResultFile: null);

        var result = await CreateDownloader(runner).DownloadAsync(CreateSpec(), progress: null);

        result.Succeeded.ShouldBeFalse();
        result.Failure!.Code.ShouldBe("unknown");
    }

    [Theory]
    [InlineData("ERROR: [bilibili] unable to download video data: HTTP Error 403: Forbidden", "http_403")]
    [InlineData("ERROR: [bilibili] HTTP Error 404: Not Found", "http_404")]
    [InlineData("ERROR: HTTP Error 412: Precondition Failed", "http_412")]
    [InlineData("ERROR: HTTP Error 429: Too Many Requests", "http_429")]
    [InlineData("ERROR: Postprocessing: Conversion failed!", "merge_failed")]
    [InlineData("ERROR: ffmpeg exited with code 1", "merge_failed")]
    [InlineData("ERROR: Requested format is not available", "format_unavailable")]
    [InlineData("ERROR: [bilibili] This video is for premium members only", "premium_required")]
    public async Task DownloadAsync_NonZeroExit_MapsToSpecificError(string standardError, string expectedCode)
    {
        var runner = new FakeProcessRunner(_ => new ProcessResult(
            1,
            string.Empty,
            standardError,
            WasOutputTruncated: false,
            TimeSpan.FromSeconds(3)));

        var result = await CreateDownloader(runner).DownloadAsync(CreateSpec(), progress: null);

        result.Succeeded.ShouldBeFalse();
        result.Failure!.Code.ShouldBe(expectedCode);
        result.Failure.UserMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task DownloadAsync_Canceled_ThrowsAndKeepsPartialFileByDefault()
    {
        var partial = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].f137.mp4.part");
        await File.WriteAllTextAsync(partial, "half");

        var runner = new FakeProcessRunner((_, _, _) =>
            throw new ProcessException(ProcessFailureKind.Canceled, "已取消", "yt-dlp.exe"));

        var exception = await Should.ThrowAsync<OperationCanceledException>(() =>
            CreateDownloader(runner).DownloadAsync(CreateSpec(), progress: null));

        exception.Message.ShouldNotBeNullOrWhiteSpace();
        File.Exists(partial).ShouldBeTrue("默认保留半成品文件以便续传");
    }

    [Fact]
    public async Task DownloadAsync_Canceled_DeletesPartialFileWhenSettingDisabled()
    {
        var partial = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].f137.mp4.part");
        await File.WriteAllTextAsync(partial, "half");

        var settings = new InMemorySettingsService(new AppSettings { KeepPartialFiles = false });
        var runner = new FakeProcessRunner((_, _, _) =>
            throw new ProcessException(ProcessFailureKind.Canceled, "已取消", "yt-dlp.exe"));

        await Should.ThrowAsync<OperationCanceledException>(() =>
            CreateDownloader(runner, settings).DownloadAsync(CreateSpec(), progress: null));

        File.Exists(partial).ShouldBeFalse();
    }

    [Fact]
    public async Task PausingPreservesFragmentsEvenWhenCancelWouldDeleteThem()
    {
        var partial = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].f137.mp4.part");
        await File.WriteAllTextAsync(partial, "half");
        var settings = new InMemorySettingsService(new AppSettings { KeepPartialFiles = false });
        var runner = new FakeProcessRunner((_, _, _) =>
            throw new ProcessException(ProcessFailureKind.Canceled, "已取消", "yt-dlp.exe"));
        await Should.ThrowAsync<OperationCanceledException>(() =>
            CreateDownloader(runner, settings).DownloadInterruptibleAsync(CreateSpec(), null, () => true, CancellationToken.None));
        File.Exists(partial).ShouldBeTrue();
    }

    [Fact]
    public async Task DownloadAsync_Timeout_ReportsNetworkTimeoutWithoutThrowing()
    {
        var runner = new FakeProcessRunner((_, _, _) =>
            throw new ProcessException(ProcessFailureKind.Timeout, "超时", "yt-dlp.exe"));

        var result = await CreateDownloader(runner).DownloadAsync(CreateSpec(), progress: null);

        result.Succeeded.ShouldBeFalse();
        result.Failure!.Code.ShouldBe(AppError.NetworkTimeout.Code);
    }

    [Fact]
    public async Task DownloadAsync_MissingYtDlp_ReturnsToolMissing()
    {
        var downloader = CreateDownloader(
            new FakeProcessRunner(_ => throw new InvalidOperationException("不应启动进程")),
            toolchain: FakeToolchainService.MissingYtDlp());

        var result = await downloader.DownloadAsync(CreateSpec(), progress: null);

        result.Failure.ShouldBe(AppError.ToolMissingYtDlp);
    }

    [Fact]
    public async Task DownloadAsync_MergeWithoutFfmpeg_ReturnsToolMissingFfmpeg()
    {
        var toolchain = new FakeToolchainServiceOnlyYtDlp();
        var downloader = CreateDownloader(
            new FakeProcessRunner(_ => throw new InvalidOperationException("不应启动进程")),
            toolchain: toolchain);

        var result = await downloader.DownloadAsync(CreateSpec(), progress: null);

        result.Failure.ShouldBe(AppError.ToolMissingFfmpeg);
    }

    [Fact]
    public async Task DownloadAsync_InvalidOutputDirectory_ReturnsOutputNotWritable()
    {
        var validator = new FakeOutputDirectoryValidator
        {
            Result = OutputDirectoryCheck.Fail(AppError.OutputNotWritable),
        };

        var downloader = CreateDownloader(
            new FakeProcessRunner(_ => throw new InvalidOperationException("不应启动进程")),
            validator: validator);

        var result = await downloader.DownloadAsync(CreateSpec(), progress: null);

        result.Failure.ShouldBe(AppError.OutputNotWritable);
        validator.CheckedDirectories.ShouldContain(_outputDirectory);
    }

    [Fact]
    public async Task DownloadAsync_ReportsProgressWithPhaseFromFormatId()
    {
        var progresses = new List<DownloadProgress>();
        var progressLines = new[]
        {
            "biliflow-progress:{\"status\": \"downloading\", \"downloaded_bytes\": 500, \"total_bytes\": 1000, " +
            "\"speed\": 100.0, \"eta\": 5, \"filename\": \"标题 [BV1xx411c7mD].f137.mp4\"}",
            "[Merger] Merging formats into \"标题 [BV1xx411c7mD].mp4\"",
            "biliflow-progress:{\"status\": \"finished\", \"downloaded_bytes\": 1000, \"total_bytes\": 1000, " +
            "\"filename\": \"标题 [BV1xx411c7mD].f137.mp4\"}",
        };

        var expectedPath = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].mp4");
        await File.WriteAllTextAsync(expectedPath, "x");

        var runner = new FakeProcessRunner((request, onLine, _) =>
        {
            foreach (var line in progressLines)
            {
                onLine?.Invoke(line);
            }

            WriteResultFile(request, expectedPath);
            return Task.FromResult(new ProcessResult(0, string.Empty, string.Empty, false, TimeSpan.FromSeconds(5)));
        });

        await CreateDownloader(runner).DownloadAsync(CreateSpec(), new DirectProgress(progresses.Add));

        progresses.ShouldContain(progress => progress.Phase == DownloadPhase.DownloadingVideo);
        progresses.ShouldContain(progress => progress.Phase == DownloadPhase.PostProcessing);
        progresses.ShouldContain(progress => progress.Phase == DownloadPhase.Completed);

        var video = progresses.First(progress => progress.Phase == DownloadPhase.DownloadingVideo);
        video.CurrentStreamLabel.ShouldBe("视频流");
        video.Percent!.Value.ShouldBe(50d, 0.001);

        // 进度必须单调不减（终态 100%）。
        progresses[^1].Percent.ShouldBe(100d);
    }

    [Fact]
    public async Task DownloadAsync_RequestContainsExpectedArguments()
    {
        var expectedPath = Path.Combine(_outputDirectory, "示例标题 [BV1xx411c7mD].mp4");
        await File.WriteAllTextAsync(expectedPath, "x");
        var runner = CreateRunner(writeResultFile: expectedPath);

        await CreateDownloader(runner).DownloadAsync(CreateSpec(), progress: null);

        var request = runner.Requests.ShouldHaveSingleItem();
        request.ExecutablePath.ShouldBe(@"C:\tools\yt-dlp.exe");
        request.Arguments.ShouldContain("--no-playlist");
        request.Arguments.ShouldContain("--progress-template");
        request.Arguments.ShouldContain("--paths");
        request.Arguments[^1].ShouldBe("https://www.bilibili.com/video/BV1xx411c7mD");
        request.Timeout.ShouldBeGreaterThan(TimeSpan.FromMinutes(1));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论。
        }
    }

    private YtDlpVideoDownloader CreateDownloader(
        FakeProcessRunner runner,
        InMemorySettingsService? settings = null,
        FakeOutputDirectoryValidator? validator = null,
        IToolchainService? toolchain = null)
        => new(
            runner,
            toolchain ?? FakeToolchainService.Ready(),
            settings ?? _settings,
            validator ?? new FakeOutputDirectoryValidator(),
            _paths,
            NullLogger<YtDlpVideoDownloader>.Instance);

    /// <summary>模拟 yt-dlp 的 <c>--print-to-file after_move:filepath</c>：把路径写进结果文件。</summary>
    private static void WriteResultFile(ProcessRequest request, string filePath)
    {
        var index = request.Arguments.ToList().IndexOf("--print-to-file");
        index.ShouldBeGreaterThanOrEqualTo(0);

        var resultFile = request.Arguments[index + 2];
        Directory.CreateDirectory(Path.GetDirectoryName(resultFile)!);
        File.WriteAllText(resultFile, filePath);
    }

    private static FakeProcessRunner CreateRunner(string? writeResultFile)
        => new((request, _, _) =>
        {
            if (writeResultFile is not null)
            {
                WriteResultFile(request, writeResultFile);
            }

            return Task.FromResult(new ProcessResult(0, string.Empty, string.Empty, false, TimeSpan.FromSeconds(1)));
        });

    private DownloadSpec CreateSpec() => new(
        Reference: new VideoReference(ParseId("BV1xx411c7mD")),
        Title: "示例标题",
        PageIndex: null,
        PartTitle: null,
        Quality: new QualityOption
        {
            Label = "1080P · AVC · 需合并",
            Selector = "137+30280",
            Height = 1080,
            Codec = "AVC",
            RequiresMerge = true,
            VideoFormatId = "137",
            AudioFormatId = "30280",
        },
        Container: OutputContainer.Mp4,
        OutputDirectory: _outputDirectory,
        ExpectedSizeBytes: 64_500_000,
        ExpectedDuration: TimeSpan.FromSeconds(245));

    private static BiliVideoId ParseId(string value)
    {
        BiliVideoId.TryParse(value, out var id).ShouldBeTrue();
        return id!;
    }

    /// <summary>同步转发的进度接收器，让断言不受线程池调度影响。</summary>
    private sealed class DirectProgress : IProgress<DownloadProgress>
    {
        private readonly Action<DownloadProgress> _onReport;

        public DirectProgress(Action<DownloadProgress> onReport) => _onReport = onReport;

        public void Report(DownloadProgress value) => _onReport(value);
    }

    /// <summary>只有 yt-dlp、没有 FFmpeg 的工具链替身。</summary>
    private sealed class FakeToolchainServiceOnlyYtDlp : IToolchainService
    {
        private readonly ToolchainStatus _status = new(
            new ToolInfo(ExternalToolKind.YtDlp, @"C:\tools\yt-dlp.exe", "2026.11.18", null),
            new ToolInfo(ExternalToolKind.Ffmpeg, null, null, "未找到 FFmpeg。"),
            DateTimeOffset.Now);

        public ToolchainStatus? LastKnown => _status;

        public Task<ToolchainStatus> DetectAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(_status);
    }
}
