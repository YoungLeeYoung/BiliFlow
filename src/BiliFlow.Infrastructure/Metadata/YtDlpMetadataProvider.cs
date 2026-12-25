using System.Text.Json;
using BiliFlow.Core;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Processes;
using BiliFlow.Core.Services;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Metadata;

/// <summary>
/// 通过 yt-dlp 的 <c>--dump-single-json</c> 获取元数据与可用格式。
/// 只调用外部进程并映射 JSON：不解析 B 站网页、不硬编码清晰度档位、不实现短链跳转。
/// </summary>
public sealed class YtDlpMetadataProvider : IVideoMetadataProvider
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(90);

    /// <summary>所有调用共用的参数：隔离用户全局配置、关掉颜色与进度、限定重试。</summary>
    private static readonly string[] CommonArguments =
    [
        "--ignore-config",
        "--no-warnings",
        "--no-progress",
        "--color", "never",
        "--socket-timeout", "15",
        "--retries", "2",
    ];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    private readonly IProcessRunner _runner;
    private readonly IToolchainService _toolchain;
    private readonly IAppSettingsService _settings;
    private readonly ILogger<YtDlpMetadataProvider> _logger;

    /// <summary>创建实例。</summary>
    public YtDlpMetadataProvider(
        IProcessRunner runner,
        IToolchainService toolchain,
        IAppSettingsService settings,
        ILogger<YtDlpMetadataProvider> logger)
    {
        _runner = runner;
        _toolchain = toolchain;
        _settings = settings;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<VideoMetadata> ProbeAsync(VideoReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return ProbeUrlAsync(reference.CanonicalUrl, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<VideoMetadata> ProbeUrlAsync(string url, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new BiliFlowException(
                AppError.Unsupported with { UserMessage = "只支持 http/https 链接。" },
                technicalDetail: url);
        }

        var executable = await ResolveYtDlpAsync(cancellationToken).ConfigureAwait(false);

        // 用"不带 ?p= 的地址" + --flat-playlist 探测：只有这样才能拿到完整分 P 列表
        // （带 ?p=N 时 yt-dlp 直接返回该 P 的视频对象，不会返回播放列表）。
        var requestedReference = BilibiliUrlParser.TryParse(url).Reference;
        var baseUrl = requestedReference is null
            ? url
            : new VideoReference(requestedReference.VideoId).CanonicalUrl;

        var listJson = await ProbeJsonAsync(executable, baseUrl, flatPlaylist: true, cancellationToken).ConfigureAwait(false);
        if (listJson.Entries is { Count: > 0 } entries)
        {
            var videos = new List<CollectionVideo>();
            foreach (var entry in entries)
            {
                var video = BilibiliUrlParser.TryParse(entry.Url).Reference ?? TryParseJsonId(entry.Id);
                if (video is not null)
                {
                    videos.Add(new CollectionVideo(video, FirstNonEmpty(entry.Title, video.VideoId.Value)!));
                }
            }

            if (videos.Count > 0 && (BilibiliUrlParser.TryParse(url).CollectionUrl is not null
                || videos.Any(x => x.Reference.VideoId != videos[0].Reference.VideoId)))
            {
                return new VideoMetadata
                {
                    Reference = videos[0].Reference,
                    Title = listJson.Title ?? "视频合集",
                    WebpageUrl = uri,
                    UploaderName = listJson.Uploader,
                    Collection = videos.DistinctBy(x => x.Reference.CanonicalUrl).ToArray(),
                };
            }
        }

        var reference = DeriveReference(listJson, uri, requestedReference);

        if (listJson.Entries is { Count: > 0 })
        {
            var parts = InterpretParts(reference.VideoId, listJson);
            var page = requestedReference?.Page ?? reference.Page ?? 1;
            var pageReference = new VideoReference(reference.VideoId, page);

            var pageJson = await ProbeJsonAsync(
                executable,
                pageReference.CanonicalUrl,
                flatPlaylist: false,
                cancellationToken).ConfigureAwait(false);

            var partReference = DeriveReference(pageJson, uri, pageReference);
            return Map(pageReference, listJson, pageJson, parts, partReference);
        }

        return Map(reference, listJson, listJson, [], reference);
    }

    /// <summary>
    /// 分 P 列表判定：同一个视频号的不同页面属于分 P。
    /// 实测 B 站 <c>--flat-playlist</c> 的条目不返回标题与时长，因此标题先占位，
    /// 选中某个分 P 后再用该 P 的探测结果回填。
    /// </summary>
    private static List<VideoPart> InterpretParts(BiliVideoId playlistVideoId, YtDlpJson json)
    {
        var entries = json.Entries ?? [];
        var videoIds = new HashSet<string>(StringComparer.Ordinal);
        var parts = new List<VideoPart>(entries.Count);

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var entryReference = BilibiliUrlParser.TryParse(entry.Url).Reference;
            var page = entryReference?.Page ?? entry.PlaylistIndex ?? index + 1;

            if (entryReference is not null)
            {
                videoIds.Add(entryReference.VideoId.Value);
            }

            parts.Add(new VideoPart(page, PartTitleNormalizer.Normalize(null, entry.Title, page), ToDuration(entry.Duration)));
        }

        if (videoIds.Count == 1 && !videoIds.Contains(playlistVideoId.Value))
        {
            throw new BiliFlowException(
                AppError.Unsupported,
                technicalDetail: $"播放列表的视频号（{playlistVideoId.Value}）与条目（{string.Join('、', videoIds)}）不一致。");
        }

        return parts
            .GroupBy(part => part.Page)
            .Select(group => group.First())
            .OrderBy(part => part.Page)
            .ToList();
    }

    /// <summary>从探测结果反推视频引用（短链、av 号、分 P、<c>_pN</c> 后缀都能覆盖）。</summary>
    private static VideoReference DeriveReference(YtDlpJson json, Uri requestedUri, VideoReference? fallback)
    {
        var fromId = TryParseJsonId(json.Id);
        var fromWebpage = BilibiliUrlParser.TryParse(json.WebpageUrl).Reference;
        var fromRequest = BilibiliUrlParser.TryParse(requestedUri.ToString()).Reference;

        var reference = fromId ?? fromWebpage ?? fromRequest ?? fallback;

        if (reference is null)
        {
            throw new BiliFlowException(
                AppError.Unsupported,
                technicalDetail: $"无法从探测结果中确定 BV/av 号：id={json.Id}，webpage_url={json.WebpageUrl}");
        }

        var page = fromWebpage?.Page ?? fromId?.Page ?? fromRequest?.Page ?? fallback?.Page;
        return page is null ? reference : new VideoReference(reference.VideoId, page);
    }

    /// <summary>解析 yt-dlp 的 <c>id</c> 字段，兼容 <c>BV17x411w7KC_p2</c> 形式。</summary>
    private static VideoReference? TryParseJsonId(string? jsonId)
    {
        if (BiliVideoId.TryParse(jsonId, out var plainId))
        {
            return new VideoReference(plainId!);
        }

        if (PartTitleNormalizer.TryParsePartId(jsonId, out var videoId, out var page)
            && BiliVideoId.TryParse(videoId, out var partId))
        {
            return new VideoReference(partId!, page);
        }

        return null;
    }

    private static VideoMetadata Map(
        VideoReference reference,
        YtDlpJson listJson,
        YtDlpJson detailJson,
        List<VideoPart> parts,
        VideoReference detailReference)
    {
        if (detailJson.IsLive == true || listJson.IsLive == true)
        {
            throw new BiliFlowException(AppError.LiveUnsupported);
        }

        var rawTitle = FirstNonEmpty(detailJson.Title, listJson.Title);
        var title = rawTitle ?? reference.VideoId.Value;
        var uploader = FirstNonEmpty(detailJson.Uploader, listJson.Uploader);
        var duration = ToDuration(detailJson.Duration ?? listJson.Duration);
        var cover = ToUri(FirstNonEmpty(detailJson.Thumbnail, listJson.Thumbnail));
        var webpage = ToUri(FirstNonEmpty(detailJson.WebpageUrl, listJson.WebpageUrl))
                      ?? new Uri(reference.CanonicalUrl);

        var formats = (detailJson.Formats ?? [])
            .Select(MapFormat)
            .Where(format => !string.IsNullOrWhiteSpace(format.FormatId))
            .ToList();

        // 分 P 标题：yt-dlp 会把视频标题与 pNN 拼进分 P 标题，这里还原成纯分 P 标题。
        if (parts.Count > 0)
        {
            var page = detailReference.Page ?? reference.Page ?? 1;
            var normalized = PartTitleNormalizer.Normalize(listJson.Title, detailJson.Title, page);
            for (var index = 0; index < parts.Count; index++)
            {
                if (parts[index].Page == page)
                {
                    parts[index] = parts[index] with { Title = normalized };
                    break;
                }
            }
        }

        return new VideoMetadata
        {
            Reference = detailReference,
            Title = title,
            UploaderName = uploader,
            Duration = duration,
            CoverUrl = cover,
            WebpageUrl = webpage,
            Parts = parts,
            Formats = formats,
        };
    }

    private static VideoFormat MapFormat(YtDlpFormatJson source) => new()
    {
        FormatId = source.FormatId ?? string.Empty,
        Extension = source.Extension ?? string.Empty,
        VideoCodec = source.VideoCodec,
        AudioCodec = source.AudioCodec,
        Width = source.Width,
        Height = source.Height,
        Fps = source.Fps,
        VideoBitrateKbps = source.VideoBitrate,
        AudioBitrateKbps = source.AudioBitrate,
        TotalBitrateKbps = source.TotalBitrate,
        FileSizeBytes = source.FileSize ?? source.FileSizeApproximate,
        FormatNote = source.FormatNote,
        DynamicRange = source.DynamicRange,
        AudioChannels = source.AudioChannels,
    };

    private async Task<string> ResolveYtDlpAsync(CancellationToken cancellationToken)
    {
        var status = _toolchain.LastKnown ?? await _toolchain.DetectAsync(cancellationToken).ConfigureAwait(false);

        if (!status.YtDlp.IsAvailable || string.IsNullOrWhiteSpace(status.YtDlp.ExecutablePath))
        {
            throw new BiliFlowException(AppError.ToolMissingYtDlp, technicalDetail: status.YtDlp.Problem);
        }

        return status.YtDlp.ExecutablePath;
    }

    private async Task<YtDlpJson> ProbeJsonAsync(
        string executable,
        string url,
        bool flatPlaylist,
        CancellationToken cancellationToken)
    {
        var arguments = new List<string>(CommonArguments)
        {
            "--dump-single-json",
            flatPlaylist ? "--flat-playlist" : "--no-playlist",
        };

        var settings = _settings.Current;
        if (settings.CookiesEnabled
            && !string.IsNullOrWhiteSpace(settings.CookiesFilePath)
            && File.Exists(settings.CookiesFilePath))
        {
            // 只使用用户显式提供的 Cookies 文件，绝不读取浏览器 Cookies。
            arguments.Add("--cookies");
            arguments.Add(settings.CookiesFilePath);
            _logger.LogInformation("探测时使用用户提供的 Cookies 文件。");
        }

        arguments.Add(url);

        ProcessResult result;
        try
        {
            result = await _runner
                .RunAsync(
                    new ProcessRequest
                    {
                        ExecutablePath = executable,
                        Arguments = arguments,
                        Timeout = ProbeTimeout,
                    },
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (ProcessException ex) when (ex.Kind == ProcessFailureKind.Canceled)
        {
            // 取消不是错误：转成标准的取消异常，交由上层静默处理。
            throw new OperationCanceledException("用户取消了探测。", ex, cancellationToken);
        }
        catch (ProcessException ex) when (ex.Kind == ProcessFailureKind.Timeout)
        {
            throw new BiliFlowException(AppError.NetworkTimeout, ex.Message, ex);
        }
        catch (ProcessException ex) when (ex.Kind is ProcessFailureKind.ExecutableNotFound or ProcessFailureKind.StartFailed)
        {
            throw new BiliFlowException(AppError.ToolMissingYtDlp, ex.Message, ex);
        }

        if (!result.Succeeded)
        {
            var error = YtDlpErrorClassifier.Classify(result.ExitCode, result.StandardError, result.StandardOutput);
            _logger.LogWarning("yt-dlp 探测失败：错误码={ErrorCode} 退出码={ExitCode}", error.Code, result.ExitCode);
            throw new BiliFlowException(error, result.SummarizeError());
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<YtDlpJson>(result.StandardOutput, SerializerOptions);
            if (parsed is null)
            {
                throw new BiliFlowException(
                    AppError.Unknown with { UserMessage = "yt-dlp 没有返回可解析的数据，请重试。" },
                    technicalDetail: "JSON 反序列化结果为 null。");
            }

            return parsed;
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "解析 yt-dlp JSON 失败。");
            throw new BiliFlowException(
                AppError.Unknown with { UserMessage = "yt-dlp 返回的数据无法解析，可能是版本过旧，请更新 yt-dlp。" },
                technicalDetail: ex.Message,
                innerException: ex);
        }
    }

    private static TimeSpan? ToDuration(double? seconds)
        => seconds is null or < 0 ? null : TimeSpan.FromSeconds(seconds.Value);

    private static string? FirstNonEmpty(params string?[] candidates)
        => candidates.FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate));

    private static Uri? ToUri(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : null;
}
