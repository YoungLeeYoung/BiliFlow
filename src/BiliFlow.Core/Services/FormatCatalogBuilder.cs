using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 把 yt-dlp 报告的原始格式列表派生为用户可选的清晰度档位。
/// 规则：只使用真实存在的格式；同一"分辨率 + 帧率 + 动态范围 + 编码"只保留最优一条；
/// 纯视频流配最佳音轨并标记"需合并"；按分辨率/帧率/码率降序排列。
/// </summary>
public static class FormatCatalogBuilder
{
    private const string UnknownResolution = "未知分辨率";

    /// <summary>构建候选档位。</summary>
    /// <param name="formats">yt-dlp 报告的格式列表。</param>
    /// <param name="container">用户期望的输出容器（影响容器兼容性偏好与提示）。</param>
    public static FormatCatalog Build(IReadOnlyList<VideoFormat> formats, OutputContainer container)
    {
        ArgumentNullException.ThrowIfNull(formats);

        if (formats.Count == 0)
        {
            return FormatCatalog.Empty;
        }

        var audios = formats.Where(format => format.IsAudioOnly).ToList();
        var videos = formats.Where(format => format.HasVideo).ToList();
        if (container is OutputContainer.Mp3 or OutputContainer.M4a)
        {
            if (audios.Count > 0)
            {
                return BuildAudioOnlyCatalog(audios) with { Warning = null };
            }

            var mixed = videos.Where(x => x.HasAudio).OrderByDescending(x => x.AudioBitrateKbps).FirstOrDefault();
            return mixed is null ? FormatCatalog.Empty : new FormatCatalog(
                [new QualityOption
                {
                    Label = "从视频提取音频",
                    Selector = mixed.FormatId,
                    IsAudioOnly = true,
                    EstimatedSizeBytes = mixed.FileSizeBytes,
                }], "没有独立音轨，将下载含声音的视频并提取音频。");
        }

        if (videos.Count == 0)
        {
            return BuildAudioOnlyCatalog(audios);
        }

        var bestAudio = SelectBestAudio(audios, container);
        var candidates = new List<Candidate>();
        foreach (var video in videos)
        {
            if (video.HasAudio)
            {
                candidates.Add(new Candidate(video, null, RequiresMerge: false));
            }
            else if (bestAudio is not null)
            {
                candidates.Add(new Candidate(video, bestAudio, RequiresMerge: true));
            }
        }

        if (candidates.Count == 0)
        {
            return new FormatCatalog([], "该视频只有视频轨、没有可用音轨，暂不支持下载。");
        }

        var options = candidates
            .GroupBy(candidate => new
            {
                candidate.Video.Height,
                FpsBucket = FpsBucket(candidate.Video.Fps),
                DynamicRange = NormalizeDynamicRange(candidate.Video.DynamicRange),
                Codec = CodecFamily(candidate.Video.VideoCodec),
            })
            .Select(group => group.OrderByDescending(candidate => QualityScore(candidate, container)).First())
            .OrderByDescending(candidate => candidate.Video.Height ?? 0)
            .ThenByDescending(candidate => candidate.Video.Fps ?? 0)
            .ThenByDescending(candidate => candidate.Video.TotalBitrateKbps ?? 0)
            .ThenBy(candidate => candidate.Video.FormatId, StringComparer.Ordinal)
            .Select(candidate => ToOption(candidate))
            .ToList();

        var warning = BuildWarning(candidates, options, container);
        return new FormatCatalog(options, warning);
    }

    private static FormatCatalog BuildAudioOnlyCatalog(List<VideoFormat> audios)
    {
        if (audios.Count == 0)
        {
            return FormatCatalog.Empty;
        }

        var options = audios
            .OrderByDescending(audio => audio.AudioBitrateKbps ?? audio.TotalBitrateKbps ?? 0)
            .ThenBy(audio => audio.FormatId, StringComparer.Ordinal)
            .Select(audio => new QualityOption
            {
                Label = $"仅音频 · {DescribeBitrate(audio.AudioBitrateKbps)} · {DescribeExtension(audio.Extension)}",
                Selector = audio.FormatId,
                EstimatedSizeBytes = audio.FileSizeBytes,
                IsAudioOnly = true,
                AudioFormatId = audio.FormatId,
            })
            .ToList();

        return new FormatCatalog(options, "该内容只提供音频，没有视频轨。");
    }

    private static QualityOption ToOption(Candidate candidate)
    {
        var video = candidate.Video;
        var audio = candidate.Audio;

        var labelParts = new List<string>
        {
            video.Height.HasValue ? $"{video.Height.Value}P" : UnknownResolution,
        };

        if (video.Fps is > 30)
        {
            labelParts.Add($"{video.Fps.Value:0.##}fps");
        }

        if (IsHdr(video.DynamicRange))
        {
            labelParts.Add("HDR");
        }

        labelParts.Add(CodecFamily(video.VideoCodec));

        if (candidate.RequiresMerge)
        {
            labelParts.Add("需合并");
        }

        return new QualityOption
        {
            Label = string.Join(" · ", labelParts),
            Selector = audio is null ? video.FormatId : $"{video.FormatId}+{audio.FormatId}",
            Height = video.Height,
            Fps = video.Fps,
            Codec = CodecFamily(video.VideoCodec),
            EstimatedSizeBytes = SumSize(video.FileSizeBytes, audio?.FileSizeBytes),
            RequiresMerge = candidate.RequiresMerge,
            VideoFormatId = video.FormatId,
            AudioFormatId = audio?.FormatId,
        };
    }

    private static string? BuildWarning(List<Candidate> candidates, List<QualityOption> options, OutputContainer container)
    {
        var warnings = new List<string>();

        if (candidates.All(candidate => candidate.RequiresMerge))
        {
            warnings.Add("该视频只提供纯视频流，下载后需要 FFmpeg 合并音视频。");
        }

        if (container == OutputContainer.Mp4 && options.Any(option => IsPoorlySupportedInMp4(option)))
        {
            warnings.Add("mp4 容器与 HEVC/AV1 编码的播放兼容性有限，必要时请改选 mkv。");
        }

        if (options.All(option => option.Height is null))
        {
            warnings.Add("该视频未提供分辨率信息，清晰度仅供参考。");
        }

        return warnings.Count == 0 ? null : string.Join(" ", warnings);
    }

    private static bool IsPoorlySupportedInMp4(QualityOption option)
        => option.Codec is "HEVC" or "AV1";

    private static VideoFormat? SelectBestAudio(List<VideoFormat> audios, OutputContainer container)
    {
        if (audios.Count == 0)
        {
            return null;
        }

        return audios
            .OrderByDescending(audio => IsContainerCompatible(audio.Extension, container) ? 1 : 0)
            .ThenByDescending(audio => audio.AudioBitrateKbps ?? audio.TotalBitrateKbps ?? 0)
            .ThenBy(audio => audio.FormatId, StringComparer.Ordinal)
            .First();
    }

    private static double QualityScore(Candidate candidate, OutputContainer container)
    {
        var score = candidate.Video.TotalBitrateKbps ?? candidate.Video.VideoBitrateKbps ?? 0;

        if (IsContainerCompatible(candidate.Video.Extension, container))
        {
            score += 1;
        }

        // 同等码率下优先不需要合并的流，减少一次 FFmpeg 调用。
        if (!candidate.RequiresMerge)
        {
            score += 0.5;
        }

        return score;
    }

    private static bool IsContainerCompatible(string extension, OutputContainer container)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return false;
        }

        return container == OutputContainer.Mp4
            ? extension.Equals("mp4", StringComparison.OrdinalIgnoreCase)
              || extension.Equals("m4a", StringComparison.OrdinalIgnoreCase)
            : extension is "mkv" or "mka" or "webm" or "mp4" or "m4a";
    }

    private static long? SumSize(long? first, long? second)
    {
        if (first is null && second is null)
        {
            return null;
        }

        return (first ?? 0) + (second ?? 0);
    }

    private static string DescribeBitrate(double? kbps)
        => kbps is null or <= 0 ? "码率未知" : $"{kbps.Value:0.#}kbps";

    private static string DescribeExtension(string extension)
        => string.IsNullOrWhiteSpace(extension) ? "未知容器" : extension.ToUpperInvariant();

    /// <summary>帧率分档：避免 59.94 与 60 被当成两档而显示重复项。</summary>
    private static int FpsBucket(double? fps) => fps switch
    {
        null => 0,
        < 26 => 24,
        < 35 => 30,
        < 55 => 50,
        _ => 60,
    };

    private static string NormalizeDynamicRange(string? dynamicRange)
        => string.IsNullOrWhiteSpace(dynamicRange) ? "SDR" : dynamicRange.Trim().ToUpperInvariant();

    private static bool IsHdr(string? dynamicRange)
        => !string.IsNullOrWhiteSpace(dynamicRange)
           && !dynamicRange.Equals("SDR", StringComparison.OrdinalIgnoreCase);

    /// <summary>把 yt-dlp 的编码串归一为易读的编码族名称。</summary>
    private static string CodecFamily(string? codec)
    {
        if (string.IsNullOrWhiteSpace(codec))
        {
            return "未知编码";
        }

        var normalized = codec.ToLowerInvariant();
        return normalized switch
        {
            _ when normalized.StartsWith("av01", StringComparison.Ordinal) => "AV1",
            _ when normalized.StartsWith("hev1", StringComparison.Ordinal)
                   || normalized.StartsWith("hvc1", StringComparison.Ordinal) => "HEVC",
            _ when normalized.StartsWith("avc1", StringComparison.Ordinal) => "AVC",
            _ when normalized.StartsWith("vp09", StringComparison.Ordinal)
                   || normalized.StartsWith("vp9", StringComparison.Ordinal) => "VP9",
            _ when normalized.StartsWith("mp4v", StringComparison.Ordinal) => "MPEG-4",
            _ => normalized.Split('.')[0].ToUpperInvariant(),
        };
    }

    private sealed record Candidate(VideoFormat Video, VideoFormat? Audio, bool RequiresMerge);
}
