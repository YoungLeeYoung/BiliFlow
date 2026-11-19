using System.Diagnostics;
using System.Globalization;
using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using BiliFlow.Core.Services;
using BiliFlow.Infrastructure.Download;
using BiliFlow.Infrastructure.Metadata;
using BiliFlow.Infrastructure.Processes;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit.Abstractions;

namespace BiliFlow.Tests.Integration;

/// <summary>
/// 真实下载验证：调用真正的 yt-dlp + FFmpeg 下载真实 B 站视频（需要网络）。
/// 找不到工具时直接返回并输出原因，保证无网/未下载工具的环境仍可通过。
/// 手动运行方式：
/// <code>
///   $env:BILIFLOW_YTDLP = "D:\Github\BiliFlow\tools\yt-dlp.exe"
///   dotnet test --filter "FullyQualifiedName~YtDlpDownloadLiveTests"
/// </code>
/// </summary>
[Collection(LiveIntegrationGroup.Name)]
public sealed class YtDlpDownloadLiveTests : IDisposable
{
    private const string VideoUrl = "https://www.bilibili.com/video/BV1GJ411x7h7";

    private readonly ITestOutputHelper _output;
    private readonly string _root;

    /// <summary>整机联机测试的总超时，避免网络异常时测试无限挂起。</summary>
    private readonly CancellationTokenSource _timeout = new(TimeSpan.FromMinutes(10));

    public YtDlpDownloadLiveTests(ITestOutputHelper output)
    {
        _output = output;
        _root = Path.Combine(Path.GetTempPath(), "biliflow-live-download", Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public async Task LiveDownload_1080pAvc_ProducesMergedMp4MatchingDuration()
    {
        if (!TryCreateContext(out var context))
        {
            return;
        }

        var metadata = await ProbeAsync(context);
        var quality = FindQuality(metadata, height: 1080, codec: "AVC");
        var spec = CreateSpec(metadata, quality, OutputContainer.Mp4, context.OutputDirectory);
        var progresses = new CollectingProgress();

        var result = await context.Downloader.DownloadAsync(spec, progresses, _timeout.Token);

        _output.WriteLine($"输出文件：{result.FilePath}（{result.FileSizeBytes} 字节）");
        _output.WriteLine($"进度条数：{progresses.Items.Count}");

        result.Succeeded.ShouldBeTrue(result.Failure?.UserMessage);
        File.Exists(result.FilePath).ShouldBeTrue();
        Path.GetExtension(result.FilePath).ShouldBe(".mp4");
        result.FileSizeBytes!.Value.ShouldBeGreaterThan(1_000_000);

        await AssertDurationMatchesAsync(context, result.FilePath!, metadata.Duration);
        AssertMonotonic(progresses);
    }

    [Fact]
    public async Task LiveDownload_720pMkv_ProducesMkvContainer()
    {
        if (!TryCreateContext(out var context))
        {
            return;
        }

        var metadata = await ProbeAsync(context);
        var quality = FindQuality(metadata, 720, candidate => candidate != "AV1");
        var spec = CreateSpec(metadata, quality, OutputContainer.Mkv, context.OutputDirectory);

        var result = await context.Downloader.DownloadAsync(spec, progress: null, _timeout.Token);

        result.Succeeded.ShouldBeTrue(result.Failure?.UserMessage);
        Path.GetExtension(result.FilePath).ShouldBe(".mkv");
        new FileInfo(result.FilePath!).Length.ShouldBeGreaterThan(100_000);
    }

    [Fact]
    public async Task LiveDownload_AudioOnly_ProducesAudioFile()
    {
        if (!TryCreateContext(out var context))
        {
            return;
        }

        var metadata = await ProbeAsync(context);
        var audioFormat = metadata.Formats
            .Where(format => format.IsAudioOnly)
            .OrderByDescending(format => format.AudioBitrateKbps ?? 0)
            .First();

        var quality = new QualityOption
        {
            Label = $"仅音频 {audioFormat.FormatId}",
            Selector = audioFormat.FormatId,
            IsAudioOnly = true,
            AudioFormatId = audioFormat.FormatId,
            EstimatedSizeBytes = audioFormat.FileSizeBytes,
        };

        var spec = CreateSpec(metadata, quality, OutputContainer.Mp4, context.OutputDirectory);

        var result = await context.Downloader.DownloadAsync(spec, progress: null, _timeout.Token);

        result.Succeeded.ShouldBeTrue(result.Failure?.UserMessage);
        new FileInfo(result.FilePath!).Length.ShouldBeGreaterThan(100_000);
        _output.WriteLine($"音频文件：{Path.GetFileName(result.FilePath)}");
    }

    [Fact]
    public async Task LiveDownload_Cancel_StopsQuicklyKeepsPartFileAndResumes()
    {
        if (!TryCreateContext(out var context))
        {
            return;
        }

        var metadata = await ProbeAsync(context);
        var quality = FindQuality(metadata, height: 1080, codec: "AVC");
        var spec = CreateSpec(metadata, quality, OutputContainer.Mp4, context.OutputDirectory);

        var existingProcesses = DownloadProcessIds();
        var progresses = new CollectingProgress();
        using var cts = new CancellationTokenSource();
        var stopwatch = Stopwatch.StartNew();

        var running = context.Downloader.DownloadAsync(spec, progresses, cts.Token);
        await WaitUntilAsync(() => progresses.Items.Any(item => item.Percent is > 1), TimeSpan.FromSeconds(90));

        await cts.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => running);
        stopwatch.Stop();

        _output.WriteLine($"从取消到返回：{stopwatch.ElapsedMilliseconds} ms");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        // 杀掉进程树后不能残留子进程（ffmpeg 由 yt-dlp 启动）。
        await Task.Delay(TimeSpan.FromSeconds(1));
        DownloadProcessIds().Except(existingProcesses).ShouldBeEmpty("取消后不应残留 yt-dlp / ffmpeg 进程");

        var partials = Directory
            .EnumerateFiles(context.OutputDirectory, "*.part", SearchOption.TopDirectoryOnly)
            .ToList();

        _output.WriteLine($"保留的半成品：{string.Join(", ", partials.Select(Path.GetFileName))}");
        partials.ShouldNotBeEmpty("默认保留 .part 以便续传");

        // 续传：第二次下载应复用 .part 并成功完成。
        var resumed = await context.Downloader.DownloadAsync(spec, progress: null, _timeout.Token);

        resumed.Succeeded.ShouldBeTrue(resumed.Failure?.UserMessage);
        File.Exists(resumed.FilePath).ShouldBeTrue();
        Directory.EnumerateFiles(context.OutputDirectory, "*.part").ShouldBeEmpty("完成后不应残留 .part");
    }

    [Fact]
    public async Task LiveDownload_UnavailableSelectedFormat_FallsBackToBestStreams()
    {
        if (!TryCreateContext(out var context))
        {
            return;
        }

        var metadata = await ProbeAsync(context);

        // 故意选一个不存在的格式：yt-dlp 的 "/" 回退链应退回 bv*+ba，最终仍然下载成功。
        var unreachable = new QualityOption
        {
            Label = "不可用的档位",
            Selector = "999999999+888888888",
            Height = 1080,
            RequiresMerge = true,
            VideoFormatId = "999999999",
            AudioFormatId = "888888888",
        };

        var spec = CreateSpec(metadata, unreachable, OutputContainer.Mp4, context.OutputDirectory);

        var result = await context.Downloader.DownloadAsync(spec, progress: null, _timeout.Token);

        _output.WriteLine($"回退下载结果：{result.FilePath}（{result.FileSizeBytes} 字节）");
        result.Succeeded.ShouldBeTrue(result.Failure?.UserMessage);
        result.FileSizeBytes!.Value.ShouldBeGreaterThan(1_000_000);
    }

    [Fact]
    public async Task LiveDownload_UnknownVideo_ReturnsActionableError()
    {
        if (!TryCreateContext(out var context))
        {
            return;
        }

        var spec = new DownloadSpec(
            Reference: new VideoReference(ParseId("BV1zz411c7zz")),
            Title: "不存在的视频",
            PageIndex: null,
            PartTitle: null,
            Quality: new QualityOption { Label = "360P", Selector = "18" },
            Container: OutputContainer.Mp4,
            OutputDirectory: context.OutputDirectory);

        var result = await context.Downloader.DownloadAsync(spec, progress: null, _timeout.Token);

        _output.WriteLine($"错误码：{result.Failure?.Code}，文案：{result.Failure?.UserMessage}");

        result.Succeeded.ShouldBeFalse();
        result.Failure.ShouldNotBeNull();
        result.Failure!.Code.ShouldNotBe("unknown", "错误分类不应落到兜底分支");
        result.Failure.UserMessage.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task LiveDownload_MergeQualityWithoutFfmpeg_FailsWithoutStartingProcess()
    {
        var ytDlpPath = ResolveTool("yt-dlp.exe");
        if (ytDlpPath is null)
        {
            _output.WriteLine("未找到 yt-dlp.exe，跳过真实下载测试。");
            return;
        }

        var outputDirectory = Path.Combine(_root, "outputs");
        var downloader = CreateDownloader(
            ytDlpPath,
            FakeToolchainService.MissingFfmpeg(ytDlpPath),
            outputDirectory);

        var quality = new QualityOption
        {
            Label = "1080P · 需合并",
            Selector = "137+30280",
            RequiresMerge = true,
            VideoFormatId = "137",
            AudioFormatId = "30280",
        };

        var spec = new DownloadSpec(
            Reference: new VideoReference(ParseId("BV1GJ411x7h7")),
            Title: "测试",
            PageIndex: null,
            PartTitle: null,
            Quality: quality,
            Container: OutputContainer.Mp4,
            OutputDirectory: outputDirectory);

        var result = await downloader.DownloadAsync(spec, progress: null, _timeout.Token);

        result.Succeeded.ShouldBeFalse();
        result.Failure.ShouldBe(AppError.ToolMissingFfmpeg);
    }

    public void Dispose()
    {
        _timeout.Dispose();

        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException ex)
        {
            _output.WriteLine($"清理临时目录失败：{ex.Message}");
        }
    }

    private static void AssertMonotonic(CollectingProgress progresses)
    {
        progresses.Items.ShouldNotBeEmpty();

        var lastPercent = double.MinValue;
        var lastPhase = progresses.Items[0].Phase;

        foreach (var item in progresses.Items)
        {
            if (item.Phase != lastPhase)
            {
                lastPhase = item.Phase;
                lastPercent = double.MinValue;
            }

            if (item.Percent is { } percent)
            {
                percent.ShouldBeGreaterThanOrEqualTo(
                    lastPercent - 0.01,
                    $"同一阶段内的百分比不能回退（{lastPhase}：{lastPercent} → {percent}）");

                lastPercent = percent;
            }
        }

        progresses.Items[^1].Phase.ShouldBe(DownloadPhase.Completed);
    }

    private async Task AssertDurationMatchesAsync(LiveContext context, string filePath, TimeSpan? expected)
    {
        if (expected is null || context.FfprobePath is null)
        {
            return;
        }

        var runner = new ProcessRunner(NullLogger<ProcessRunner>.Instance);
        var result = await runner.RunAsync(
            new ProcessRequest
            {
                ExecutablePath = context.FfprobePath,
                Arguments =
                [
                    "-v", "error",
                    "-show_entries", "format=duration",
                    "-of", "default=noprint_wrappers=1:nokey=1",
                    filePath,
                ],
                Timeout = TimeSpan.FromSeconds(30),
            },
            cancellationToken: _timeout.Token);

        result.Succeeded.ShouldBeTrue(result.SummarizeError());

        var seconds = double.Parse(result.StandardOutput.Trim(), CultureInfo.InvariantCulture);
        _output.WriteLine($"ffprobe 时长：{seconds:F2}s，探测时长：{expected.Value.TotalSeconds:F2}s");

        Math.Abs(seconds - expected.Value.TotalSeconds).ShouldBeLessThan(2.0, "下载产物时长应与探测结果一致（±2 秒）");
    }

    private async Task<VideoMetadata> ProbeAsync(LiveContext context)
    {
        var provider = new YtDlpMetadataProvider(
            new ProcessRunner(NullLogger<ProcessRunner>.Instance),
            FakeToolchainService.Ready(context.YtDlpPath, context.FfmpegPath!),
            new InMemorySettingsService(),
            NullLogger<YtDlpMetadataProvider>.Instance);

        var metadata = await provider.ProbeUrlAsync(VideoUrl, _timeout.Token);
        _output.WriteLine($"探测完成：{metadata.Title}（{metadata.Formats.Count} 个格式）");
        return metadata;
    }

    private static QualityOption FindQuality(
        VideoMetadata metadata,
        int height,
        string codec,
        OutputContainer container = OutputContainer.Mp4)
        => FindQuality(metadata, height, candidate => string.Equals(candidate, codec, StringComparison.Ordinal), container);

    private static QualityOption FindQuality(
        VideoMetadata metadata,
        int height,
        Func<string, bool> codecPredicate,
        OutputContainer container = OutputContainer.Mp4)
    {
        var catalog = FormatCatalogBuilder.Build(metadata.Formats, container);
        catalog.HasOptions.ShouldBeTrue(catalog.Warning);

        var quality = catalog.Options.FirstOrDefault(option =>
            option.Height == height
            && option.Codec is { } codec
            && codecPredicate(codec));

        quality.ShouldNotBeNull($"该视频应提供 {height}P 且满足编码条件的档位");
        return quality;
    }

    private static DownloadSpec CreateSpec(
        VideoMetadata metadata,
        QualityOption quality,
        OutputContainer container,
        string outputDirectory)
        => new(
            Reference: metadata.Reference,
            Title: metadata.Title,
            PageIndex: metadata.Reference.Page,
            PartTitle: null,
            Quality: quality,
            Container: container,
            OutputDirectory: outputDirectory,
            IsMultiPart: metadata.IsMultiPart,
            ExpectedSizeBytes: quality.EstimatedSizeBytes,
            ExpectedDuration: metadata.Duration);

    private YtDlpVideoDownloader CreateDownloader(
        string ytDlpPath,
        FakeToolchainService toolchain,
        string outputDirectory)
    {
        var paths = new TestAppPaths(Path.Combine(_root, "app"));
        var settings = new InMemorySettingsService(new AppSettings
        {
            DownloadDirectory = outputDirectory,
            KeepPartialFiles = true,
        });

        return new YtDlpVideoDownloader(
            new ProcessRunner(NullLogger<ProcessRunner>.Instance),
            toolchain,
            settings,
            new OutputDirectoryValidator(NullLogger<OutputDirectoryValidator>.Instance),
            paths,
            NullLogger<YtDlpVideoDownloader>.Instance);
    }

    private bool TryCreateContext(out LiveContext context)
    {
        context = null!;

        var ytDlpPath = ResolveTool("yt-dlp.exe");
        if (ytDlpPath is null)
        {
            _output.WriteLine("未找到 yt-dlp.exe，跳过真实下载测试（见 build/fetch-yt-dlp.ps1）。");
            return false;
        }

        var ffmpegPath = ResolveTool(Path.Combine("ffmpeg", "ffmpeg.exe"));
        if (ffmpegPath is null)
        {
            _output.WriteLine("未找到 ffmpeg.exe，跳过需要合并的真实下载测试（见 build/fetch-ffmpeg.ps1）。");
            return false;
        }

        var ffprobe = Path.Combine(Path.GetDirectoryName(ffmpegPath)!, "ffprobe.exe");
        var outputDirectory = Path.Combine(_root, "outputs");
        Directory.CreateDirectory(outputDirectory);

        _output.WriteLine($"使用 yt-dlp：{ytDlpPath}");
        _output.WriteLine($"使用 FFmpeg：{ffmpegPath}");

        context = new LiveContext(
            CreateDownloader(ytDlpPath, FakeToolchainService.Ready(ytDlpPath, ffmpegPath), outputDirectory),
            ytDlpPath,
            ffmpegPath,
            File.Exists(ffprobe) ? ffprobe : null,
            outputDirectory);

        return true;
    }

    /// <summary>在 <c>tools/</c> 下查找外部工具（支持环境变量覆盖 yt-dlp 路径）。</summary>
    private static string? ResolveTool(string relativePath)
    {
        var configured = Environment.GetEnvironmentVariable("BILIFLOW_YTDLP");
        if (relativePath.EndsWith("yt-dlp.exe", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(configured)
            && File.Exists(configured))
        {
            return configured;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tools", relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static HashSet<int> DownloadProcessIds()
        => ProcessIds("yt-dlp").Concat(ProcessIds("ffmpeg")).ToHashSet();

    private static HashSet<int> ProcessIds(string name)
    {
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                ids.Add(process.Id);
            }
        }

        return ids;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !condition())
        {
            await Task.Delay(200);
        }
    }

    private static BiliVideoId ParseId(string value)
    {
        BiliVideoId.TryParse(value, out var id).ShouldBeTrue();
        return id!;
    }

    private sealed record LiveContext(
        YtDlpVideoDownloader Downloader,
        string YtDlpPath,
        string FfmpegPath,
        string? FfprobePath,
        string OutputDirectory);

    /// <summary>线程安全的进度收集器，用于验证单调性与终态。</summary>
    private sealed class CollectingProgress : IProgress<DownloadProgress>
    {
        private readonly List<DownloadProgress> _items = [];
        private readonly Lock _gate = new();

        public List<DownloadProgress> Items
        {
            get
            {
                lock (_gate)
                {
                    return [.. _items];
                }
            }
        }

        public void Report(DownloadProgress value)
        {
            lock (_gate)
            {
                _items.Add(value);
            }
        }
    }
}
