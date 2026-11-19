using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;

namespace BiliFlow.Infrastructure.Download;

/// <summary>
/// 把 yt-dlp 的进度行（<c>biliflow-progress:{json}</c>）转换为领域进度模型。
/// 只解析机器可读 JSON，不解析 <c>[download] 42.3%</c> 这类终端文本（见 ADR 0002）。
/// </summary>
public static partial class YtDlpProgressParser
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>判断一行是否为进度行，并解析出 JSON。</summary>
    /// <param name="line">进程输出的一行。</param>
    /// <param name="progress">解析结果。</param>
    public static bool TryParseLine(string line, out YtDlpProgressJson? progress)
    {
        progress = null;

        if (string.IsNullOrWhiteSpace(line)
            || !line.StartsWith(YtDlpDownloadArguments.ProgressPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var payload = line[YtDlpDownloadArguments.ProgressPrefix.Length..].Trim();
        if (payload.Length == 0)
        {
            return false;
        }

        try
        {
            progress = JsonSerializer.Deserialize<YtDlpProgressJson>(payload, SerializerOptions);
            return progress is not null;
        }
        catch (JsonException)
        {
            // 单行脏数据不能影响下载：交由调用方记录 debug 日志后忽略。
            return false;
        }
    }

    /// <summary>
    /// 从文件名中提取格式 ID（yt-dlp 的命名形如 <c>标题 [BV1xx].f30080.mp4</c>）。
    /// </summary>
    public static bool TryGetFormatId(string? fileName, out string formatId)
    {
        formatId = string.Empty;

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var match = FormatIdPattern().Match(Path.GetFileName(fileName));
        if (!match.Success)
        {
            return false;
        }

        formatId = match.Groups["id"].Value;
        return formatId.Length > 0;
    }

    /// <summary>把 JSON 映射为统一的进度模型。</summary>
    /// <param name="json">已解析的进度 JSON。</param>
    /// <param name="phase">当前阶段（由调用方根据流/阶段行判断）。</param>
    /// <param name="streamLabel">当前流说明，例如 <c>视频流</c>。</param>
    /// <param name="isStreamFinished">该流是否刚刚完成（<c>status == finished</c>）。</param>
    public static DownloadProgress ToProgress(
        YtDlpProgressJson json,
        DownloadPhase phase,
        string? streamLabel,
        out bool isStreamFinished)
    {
        ArgumentNullException.ThrowIfNull(json);

        isStreamFinished = string.Equals(json.Status, "finished", StringComparison.OrdinalIgnoreCase);

        var downloaded = Normalize(json.DownloadedBytes);
        var total = Normalize(json.TotalBytes) ?? Normalize(json.TotalBytesEstimate);
        var speed = NormalizeSpeed(json.Speed);
        var percent = CalculatePercent(downloaded, total, json.FragmentIndex, json.FragmentCount);
        var remaining = CalculateRemaining(json.EtaSeconds, downloaded, total, speed);

        return new DownloadProgress(
            Phase: phase,
            Percent: isStreamFinished ? 100 : percent,
            BytesDownloaded: downloaded,
            BytesTotal: total,
            BytesPerSecond: speed,
            Remaining: remaining,
            FragmentIndex: json.FragmentIndex,
            FragmentCount: json.FragmentCount,
            CurrentStreamLabel: streamLabel,
            Message: null);
    }

    /// <summary>百分比：优先按字节算，其次按分片数算；都算不出时返回空（界面显示"准备中"）。</summary>
    public static double? CalculatePercent(long? downloaded, long? total, int? fragmentIndex, int? fragmentCount)
    {
        if (downloaded is { } done && total is { } size && size > 0)
        {
            return Math.Clamp(done * 100.0 / size, 0, 100);
        }

        if (fragmentIndex is { } index && fragmentCount is { } count && count > 0)
        {
            return Math.Clamp((index + 1) * 100.0 / count, 0, 100);
        }

        return null;
    }

    private static TimeSpan? CalculateRemaining(double? etaSeconds, long? downloaded, long? total, double? speed)
    {
        if (etaSeconds is { } eta && eta > 0 && !double.IsNaN(eta) && !double.IsInfinity(eta))
        {
            return TimeSpan.FromSeconds(Math.Min(eta, TimeSpan.FromDays(30).TotalSeconds));
        }

        if (downloaded is { } done && total is { } size && speed is { } bytesPerSecond && bytesPerSecond > 0 && size > done)
        {
            return TimeSpan.FromSeconds((size - done) / bytesPerSecond);
        }

        return null;
    }

    private static long? Normalize(long? value) => value is > 0 ? value : null;

    private static double? NormalizeSpeed(double? value)
        => value is { } speed && speed > 0 && !double.IsNaN(speed) && !double.IsInfinity(speed) ? speed : null;

    [GeneratedRegex(@"\.f(?<id>[^./\\]+)\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FormatIdPattern();

    /// <summary>便于日志输出的单行摘要。</summary>
    public static string Describe(YtDlpProgressJson json)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"status={json.Status} 已下载={json.DownloadedBytes?.ToString(CultureInfo.InvariantCulture) ?? "-"} 总大小={(json.TotalBytes ?? json.TotalBytesEstimate)?.ToString(CultureInfo.InvariantCulture) ?? "-"} 速度={json.Speed?.ToString("F0", CultureInfo.InvariantCulture) ?? "-"}");
}
