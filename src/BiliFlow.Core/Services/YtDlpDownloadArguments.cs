using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 构建 yt-dlp 下载参数。纯函数：不访问文件系统、不启动进程，因此可以用"金标准"字符串列表直接比对。
/// 参数含义见 <c>docs/PROJECT_PLAN.md</c> 附录 A.3。
/// </summary>
public static class YtDlpDownloadArguments
{
    /// <summary>
    /// 进度行前缀。yt-dlp 的 <c>--progress-template</c> 会把第一个 <c>download:</c> 当作类型前缀吃掉，
    /// 所以模板里必须再带一个自有前缀，才能把进度行与普通日志行区分开（见 ADR 0002）。
    /// </summary>
    public const string ProgressPrefix = "biliflow-progress:";

    /// <summary>下载文件名模板：标题 + 视频号，后缀由 yt-dlp 决定。</summary>
    public const string OutputTemplate = "%(title)s [%(id)s].%(ext)s";

    /// <summary>构建完整参数列表（不含可执行文件本身）。</summary>
    /// <param name="spec">下载描述。</param>
    /// <param name="ffmpegDirectory">FFmpeg 所在目录；仅在需要合并时写入参数。</param>
    /// <param name="resultFilePath">接收最终文件路径的文件（<c>--print-to-file after_move:filepath</c>）。</param>
    /// <param name="rateLimitMiB">每个任务的限速（MiB/s），0 表示不限速。</param>
    public static IReadOnlyList<string> Build(DownloadSpec spec, string? ffmpegDirectory, string resultFilePath, int rateLimitMiB = 0)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.OutputDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultFilePath);

        var arguments = new List<string>
        {
            "--ignore-config",
            "--no-warnings",
            "--color", "never",
            "--newline",
            "--progress-delta", "0.5",
            "--progress-template", $"download:{ProgressPrefix}%(progress)j",
            "--no-simulate",
            "--no-playlist",
            "--continue",
            "--windows-filenames",
            "--trim-filenames", "150",
            "--retries", "3",
            "--paths", spec.OutputDirectory,
            "--output", MediaFileName.Stem(spec) is { } stem ? stem + ".%(ext)s" : OutputTemplate,
            "--print-to-file", "after_move:filepath", resultFilePath,
            "--format", BuildFormatSelector(spec.Quality),
        };

        var extract = spec.Container is OutputContainer.Mp3 or OutputContainer.M4a;
        if (extract)
        {
            arguments.AddRange(["--extract-audio", "--audio-format", ContainerArgument(spec.Container)]);
        }
        else if (spec.Quality.RequiresMerge && !spec.Quality.IsAudioOnly)
        {
            arguments.AddRange(["--merge-output-format", ContainerArgument(spec.Container)]);
        }

        if ((extract || (spec.Quality.RequiresMerge && !spec.Quality.IsAudioOnly)) && !string.IsNullOrWhiteSpace(ffmpegDirectory))
        {
            arguments.AddRange(["--ffmpeg-location", ffmpegDirectory]);
        }

        if (spec.Extras.Cover)
        {
            arguments.Add("--write-thumbnail");
        }

        if (spec.Extras.Subtitles || spec.Extras.Danmaku)
        {
            var languages = spec.Extras.Subtitles ? (spec.Extras.Danmaku ? "all" : "all,-danmaku") : "danmaku";
            arguments.AddRange(["--write-subs", "--sub-langs", languages]);
        }

        if (rateLimitMiB > 0)
        {
            arguments.Add("--limit-rate");
            arguments.Add((rateLimitMiB * 1024L * 1024L).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(spec.CookiesFilePath))
        {
            arguments.Add("--cookies");
            arguments.Add(spec.CookiesFilePath);
        }

        arguments.Add(spec.OverwriteExisting ? "--force-overwrites" : "--no-overwrites");
        arguments.Add(spec.CanonicalUrl);

        return arguments;
    }

    /// <summary>
    /// 选择器 + 回退链：首选用户选中的档位；该档位不可用时退回"最佳视频 + 最佳音频"，再退回"最佳混合流"。
    /// 回退链是 yt-dlp 的 <c>/</c> 语法，不是本项目自己实现的重试。
    /// </summary>
    public static string BuildFormatSelector(QualityOption quality)
    {
        ArgumentNullException.ThrowIfNull(quality);

        var fallback = quality.IsAudioOnly ? "ba/b" : "bv*+ba/b";
        var selector = quality.Selector?.Trim();

        return string.IsNullOrWhiteSpace(selector) || string.Equals(selector, fallback, StringComparison.Ordinal)
            ? fallback
            : $"{selector}/{fallback}";
    }

    /// <summary>容器枚举到 yt-dlp 参数的映射。</summary>
    public static string ContainerArgument(OutputContainer container)
        => container.ToString().ToLowerInvariant();
}
