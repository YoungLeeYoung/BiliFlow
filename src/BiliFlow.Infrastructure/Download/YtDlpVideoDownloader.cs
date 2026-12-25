using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using BiliFlow.Core.Services;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Download;

/// <summary>
/// 通过 yt-dlp 执行一次下载：构建参数 → 流式解析进度 → 定位产物 → 归类错误。
/// 不负责排队与重试（M3 的队列层职责），也不写历史库（M4）。
/// </summary>
public sealed class YtDlpVideoDownloader : IVideoDownloader
{
    /// <summary>单次下载的超时上限；超时后会终止整棵进程树（含 ffmpeg）。</summary>
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromHours(6);

    /// <summary>合并时需要同时容纳两条流与产物，因此按估算大小的 2 倍再加这段余量预检磁盘。</summary>
    private const long MergeHeadroomBytes = 128L * 1024 * 1024;

    private readonly IProcessRunner _runner;
    private readonly IToolchainService _toolchain;
    private readonly IAppSettingsService _settings;
    private readonly IOutputDirectoryValidator _directoryValidator;
    private readonly IAppPaths _paths;
    private readonly ILogger<YtDlpVideoDownloader> _logger;

    /// <summary>创建实例。</summary>
    public YtDlpVideoDownloader(
        IProcessRunner runner,
        IToolchainService toolchain,
        IAppSettingsService settings,
        IOutputDirectoryValidator directoryValidator,
        IAppPaths paths,
        ILogger<YtDlpVideoDownloader> logger)
    {
        _runner = runner;
        _toolchain = toolchain;
        _settings = settings;
        _directoryValidator = directoryValidator;
        _paths = paths;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<DownloadResult> DownloadAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken = default)
        => DownloadInterruptibleAsync(spec, progress, static () => false, cancellationToken);

    /// <inheritdoc />
    public async Task<DownloadResult> DownloadInterruptibleAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        Func<bool> isPausing,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(isPausing);
        ArgumentNullException.ThrowIfNull(spec);

        var toolchain = _toolchain.LastKnown ?? await _toolchain.DetectAsync(cancellationToken).ConfigureAwait(false);
        if (!toolchain.CanProbe || toolchain.YtDlp.ExecutablePath is not { } ytDlpPath)
        {
            return DownloadResult.Failed(AppError.ToolMissingYtDlp);
        }

        var selection = FormatSelectionPolicy.Evaluate(spec.Quality, spec.Container, toolchain.CanMerge);
        if (!selection.CanProceed)
        {
            _logger.LogWarning("所选档位无法下载：{Reason}", selection.Error?.Code);
            return DownloadResult.Failed(selection.Error ?? AppError.Unknown);
        }

        if (selection.Warning is { } warning)
        {
            _logger.LogInformation("下载提示：{Warning}", warning);
        }

        var directoryCheck = _directoryValidator.Validate(spec.OutputDirectory, RequiredBytes(spec));
        if (!directoryCheck.IsValid)
        {
            _logger.LogWarning("输出目录校验失败：{Reason}", directoryCheck.Error?.Code);
            return DownloadResult.Failed(directoryCheck.Error ?? AppError.OutputNotWritable);
        }

        var jobDirectory = Path.Combine(_paths.TempDirectory, "jobs", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(spec.OutputDirectory);
            Directory.CreateDirectory(jobDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogError(ex, "创建下载目录失败：{Directory}", spec.OutputDirectory);
            return DownloadResult.Failed(AppError.OutputNotWritable);
        }

        var resultFilePath = Path.Combine(jobDirectory, "result.txt");

        try
        {
            progress?.Report(new DownloadProgress(DownloadPhase.Preparing, Message: "准备下载…"));

            var ffmpegDirectory = toolchain.Ffmpeg.ExecutablePath is { Length: > 0 } ffmpeg
                ? Path.GetDirectoryName(ffmpeg)
                : null;

            var arguments = YtDlpDownloadArguments.Build(spec, ffmpegDirectory, resultFilePath, _settings.Current.RateLimitMiB);
            var handler = new DownloadOutputHandler(spec, progress, _logger);

            var request = new ProcessRequest
            {
                ExecutablePath = ytDlpPath,
                Arguments = arguments,
                Timeout = DownloadTimeout,
                MaxStandardOutputCharacters = 2 * 1024 * 1024,
                MaxStandardErrorCharacters = 256 * 1024,
            };

            _logger.LogInformation(
                "开始下载：{Name} 清晰度={Quality} 容器={Container} 目录={Directory}",
                spec.DisplayName,
                spec.Quality.Label,
                YtDlpDownloadArguments.ContainerArgument(spec.Container),
                spec.OutputDirectory);

            ProcessResult result;
            try
            {
                result = await _runner.RunAsync(request, handler.OnLine, cancellationToken).ConfigureAwait(false);
            }
            catch (ProcessException ex) when (ex.Kind == ProcessFailureKind.Canceled)
            {
                handler.ReportCanceled();
                if (!isPausing())
                {
                    CleanupPartialFiles(spec);
                }

                throw new OperationCanceledException("用户取消了下载。", ex, cancellationToken);
            }
            catch (ProcessException ex) when (ex.Kind == ProcessFailureKind.Timeout)
            {
                CleanupPartialFiles(spec);
                return DownloadResult.Failed(
                    AppError.NetworkTimeout with { UserMessage = "下载超过预设时限已终止，可重试或改用更低的清晰度。" });
            }
            catch (ProcessException ex)
            {
                _logger.LogError(ex, "无法启动下载进程：{Executable}", ytDlpPath);

                return DownloadResult.Failed(ex.Kind == ProcessFailureKind.ExecutableNotFound
                    ? AppError.ToolMissingYtDlp
                    : AppError.Unknown with { UserMessage = "无法启动 yt-dlp：" + ex.Message });
            }

            if (!result.Succeeded)
            {
                var failure = YtDlpErrorClassifier.Classify(result.ExitCode, result.StandardError, result.StandardOutput);
                _logger.LogWarning(
                    "下载失败：错误码={ErrorCode} 退出码={ExitCode} 摘要={Summary}",
                    failure.Code,
                    result.ExitCode,
                    result.SummarizeError());

                return DownloadResult.Failed(failure);
            }

            var filePath = LocateResultFile(spec, resultFilePath);
            if (filePath is null)
            {
                _logger.LogWarning("下载进程成功结束但未找到输出文件：{Directory}", spec.OutputDirectory);
                return DownloadResult.Failed(
                    AppError.Unknown with { UserMessage = "下载已结束，但没有找到输出文件，请检查下载目录。" });
            }

            var size = TryGetFileSize(filePath);
            handler.ReportCompleted(filePath, size);

            _logger.LogInformation("下载完成：{Path}（{Size} 字节）", filePath, size);

            return DownloadResult.Success(filePath, size);
        }
        finally
        {
            TryDeleteDirectory(jobDirectory);
        }
    }

    /// <summary>按估算大小预留 2 倍空间并附加合并余量；大小未知时只校验可写性。</summary>
    private static long? RequiredBytes(DownloadSpec spec)
        => spec.ExpectedSizeBytes is { } size and > 0 ? (size * 2) + MergeHeadroomBytes : null;

    private static long? TryGetFileSize(string path)
    {
        try
        {
            return new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// 优先使用 <c>--print-to-file after_move:filepath</c> 写出的路径；缺失或失效时回退到目录扫描（并记 warning）。
    /// </summary>
    private string? LocateResultFile(DownloadSpec spec, string resultFilePath)
    {
        if (File.Exists(resultFilePath))
        {
            var recorded = ReadRecordedPath(resultFilePath);
            if (recorded is { Length: > 0 })
            {
                var resolved = Path.IsPathRooted(recorded)
                    ? recorded
                    : Path.Combine(spec.OutputDirectory, recorded);

                if (File.Exists(resolved) && MatchesMedia(spec, resolved))
                {
                    return resolved;
                }

                _logger.LogWarning("yt-dlp 记录的输出文件不存在：{Recorded}", recorded);
            }
        }
        else
        {
            _logger.LogWarning("yt-dlp 未写出结果文件（--print-to-file），回退到目录扫描。");
        }

        return ScanOutputDirectory(spec);
    }

    private string? ReadRecordedPath(string resultFilePath)
    {
        try
        {
            var text = File.ReadAllText(resultFilePath).Trim().Trim('"');
            return text.Length == 0 ? null : text;
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "读取结果文件失败：{Path}", resultFilePath);
            return null;
        }
    }

    /// <summary>回退定位：在输出目录里找带该视频号、最近写入且体积大于 0 的媒体文件。</summary>
    private string? ScanOutputDirectory(DownloadSpec spec)
    {
        if (!Directory.Exists(spec.OutputDirectory))
        {
            return null;
        }

        var videoId = spec.Reference.VideoId.Value;

        var expectedStem = MediaFileName.Stem(spec);
        var candidates = Directory
            .EnumerateFiles(spec.OutputDirectory, "*", SearchOption.TopDirectoryOnly)
            .Where(path => MatchesMedia(spec, path))
            .Where(path => expectedStem is null || Path.GetFileNameWithoutExtension(path).Equals(expectedStem, StringComparison.OrdinalIgnoreCase))
            .Where(path => Path.GetFileName(path).Contains(videoId, StringComparison.OrdinalIgnoreCase))
            .Select(path => new FileInfo(path))
            .Where(info => info.Length > 0)
            .OrderByDescending(info => info.LastWriteTimeUtc)
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        var found = candidates[0];
        _logger.LogWarning("回退定位到输出文件：{Path}", found.FullName);
        return found.FullName;
    }

    private static bool MatchesMedia(DownloadSpec spec, string path)
    {
        var extension = Path.GetExtension(path);
        if (spec.Container is OutputContainer.Mp3 or OutputContainer.M4a)
        {
            return extension.Equals("." + YtDlpDownloadArguments.ContainerArgument(spec.Container), StringComparison.OrdinalIgnoreCase);
        }

        return IsMediaFile(path) && (spec.Quality.IsAudioOnly
            || extension.ToLowerInvariant() is not (".mp3" or ".m4a" or ".aac" or ".opus"));
    }

    private static bool IsMediaFile(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.ToLowerInvariant() switch
        {
            ".mp4" or ".mkv" or ".m4a" or ".webm" or ".flv" or ".mov" or ".mp3" or ".aac" or ".opus" => true,
            _ => false,
        };
    }

    /// <summary>取消或超时后按用户设置处理半成品：默认保留 <c>.part</c> 以便续传。</summary>
    private void CleanupPartialFiles(DownloadSpec spec)
    {
        if (_settings.Current.KeepPartialFiles || spec.IsMultiPart)
        {
            _logger.LogInformation("按设置保留半成品文件，下次可续传：{Directory}", spec.OutputDirectory);
            return;
        }

        if (!Directory.Exists(spec.OutputDirectory))
        {
            return;
        }

        var videoId = spec.Reference.VideoId.Value;

        var stem = MediaFileName.Stem(spec);
        foreach (var path in Directory.EnumerateFiles(spec.OutputDirectory, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(path);
            if (!name.Contains(videoId, StringComparison.OrdinalIgnoreCase)
                || (stem is not null && !name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var isPartial = name.EndsWith(".part", StringComparison.OrdinalIgnoreCase)
                            || name.EndsWith(".ytdl", StringComparison.OrdinalIgnoreCase)
                            || YtDlpProgressParser.TryGetFormatId(name, out _);

            if (!isPartial)
            {
                continue;
            }

            try
            {
                File.Delete(path);
                _logger.LogInformation("已删除半成品文件：{Path}", name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "删除半成品文件失败：{Path}", name);
            }
        }
    }

    private void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "清理任务临时目录失败：{Directory}", directory);
        }
    }

    /// <summary>
    /// 进度行处理器：只认 <c>biliflow-progress:</c> 前缀的 JSON 行；阶段变化由 yt-dlp 的固定前缀行判断。
    /// 本类型的方法只在进程输出读取线程上被调用。
    /// </summary>
    private sealed class DownloadOutputHandler
    {
        private static readonly (string Marker, DownloadPhase Phase)[] PhaseMarkers =
        [
            ("[Merger]", DownloadPhase.PostProcessing),
            ("[ExtractAudio]", DownloadPhase.PostProcessing),
            ("[VideoConvertor]", DownloadPhase.PostProcessing),
            ("[VideoRemuxer]", DownloadPhase.PostProcessing),
            ("[FixupM4a]", DownloadPhase.PostProcessing),
            ("[Metadata]", DownloadPhase.PostProcessing),
            ("[EmbedThumbnail]", DownloadPhase.PostProcessing),
            ("[MoveFiles]", DownloadPhase.Finalizing),
        ];

        private readonly DownloadSpec _spec;
        private readonly IProgress<DownloadProgress>? _progress;
        private readonly ILogger _logger;
        private readonly ProgressThrottle _throttle = new();

        private DownloadPhase _phase = DownloadPhase.Preparing;

        public DownloadOutputHandler(DownloadSpec spec, IProgress<DownloadProgress>? progress, ILogger logger)
        {
            _spec = spec;
            _progress = progress;
            _logger = logger;
        }

        public void OnLine(string line)
        {
            if (YtDlpProgressParser.TryParseLine(line, out var json) && json is not null)
            {
                OnProgressJson(json);
                return;
            }

            if (TryDetectPhase(line, out var phase))
            {
                SetPhase(phase);
                return;
            }

            // yt-dlp 在开始写某条流前会打印目标文件，这里可以提前把阶段切到"视频/音频"。
            if (line.StartsWith("[download] Destination:", StringComparison.Ordinal)
                && YtDlpProgressParser.TryGetFormatId(line, out var formatId))
            {
                _phase = ResolveStreamPhase(formatId);
            }
        }

        public void ReportCanceled()
            => Publish(new DownloadProgress(DownloadPhase.Finalizing, Message: "已取消"));

        public void ReportCompleted(string filePath, long? size)
            => Publish(new DownloadProgress(
                DownloadPhase.Completed,
                Percent: 100,
                BytesDownloaded: size,
                BytesTotal: size,
                Remaining: TimeSpan.Zero,
                Message: "下载完成：" + Path.GetFileName(filePath)));

        private void OnProgressJson(YtDlpProgressJson json)
        {
            string? streamLabel = null;

            if (YtDlpProgressParser.TryGetFormatId(json.FileName, out var formatId))
            {
                _phase = ResolveStreamPhase(formatId);
                streamLabel = LabelFor(_phase);
            }

            var progress = YtDlpProgressParser.ToProgress(json, _phase, streamLabel, out _);
            Publish(progress);
        }

        /// <summary>用格式 ID 判断当前流属于视频还是音频；都不是时保持上次判断。</summary>
        private DownloadPhase ResolveStreamPhase(string formatId)
        {
            if (string.Equals(formatId, _spec.Quality.VideoFormatId, StringComparison.Ordinal))
            {
                return DownloadPhase.DownloadingVideo;
            }

            if (string.Equals(formatId, _spec.Quality.AudioFormatId, StringComparison.Ordinal))
            {
                return DownloadPhase.DownloadingAudio;
            }

            return _phase is DownloadPhase.DownloadingVideo or DownloadPhase.DownloadingAudio
                ? _phase
                : DownloadPhase.DownloadingVideo;
        }

        private static string? LabelFor(DownloadPhase phase) => phase switch
        {
            DownloadPhase.DownloadingVideo => "视频流",
            DownloadPhase.DownloadingAudio => "音频流",
            DownloadPhase.PostProcessing => "合并中",
            DownloadPhase.Finalizing => "整理文件",
            _ => null,
        };

        private void SetPhase(DownloadPhase phase)
        {
            if (_phase == phase)
            {
                return;
            }

            _phase = phase;
            _logger.LogDebug("下载阶段切换：{Phase}", phase);

            Publish(new DownloadProgress(phase, CurrentStreamLabel: LabelFor(phase), Message: LabelFor(phase)));
        }

        private void Publish(DownloadProgress progress)
        {
            if (_progress is null)
            {
                return;
            }

            if (!_throttle.ShouldPublish(progress, DateTimeOffset.UtcNow))
            {
                return;
            }

            try
            {
                _progress.Report(progress);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 进度回调失败不能影响下载本身。
                _logger.LogDebug(ex, "进度回调抛出异常，已忽略。");
            }
        }

        private static bool TryDetectPhase(string line, out DownloadPhase phase)
        {
            foreach (var (marker, candidate) in PhaseMarkers)
            {
                if (line.StartsWith(marker, StringComparison.Ordinal))
                {
                    phase = candidate;
                    return true;
                }
            }

            phase = default;
            return false;
        }
    }
}
