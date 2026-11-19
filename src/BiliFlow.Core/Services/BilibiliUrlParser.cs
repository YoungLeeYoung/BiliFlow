using System.Globalization;
using System.Text.RegularExpressions;
using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// B 站视频链接解析（纯函数、无网络、无进程）。
/// 当前支持：BV 号、av 号、<c>www/m.bilibili.com/video/...</c> 页面地址、<c>?p=N</c> 分 P 参数。
/// 短链（b23.tv）需跳转解析，留待 M1 处理，此处明确拒绝而不是猜测。
/// </summary>
public static partial class BilibiliUrlParser
{
    private static readonly string[] AllowedHosts = ["bilibili.com", "b23.tv", "bili2233.cn"];

    private static readonly char[] UrlTailTrimChars =
    [
        ')', ']', '}', '>', ',', '.', ';', '"', '\'', '。', '，', '）', '】', '、',
    ];

    /// <summary>解析用户输入（可以是一段含链接的文本），返回规范化引用或错误文案。</summary>
    public static UrlParseResult TryParse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return UrlParseResult.Failure("请输入 B 站视频链接，或直接粘贴 BV / av 号。");
        }

        var text = input.Trim();

        if (BiliVideoId.TryParse(text, out var bareId))
        {
            return UrlParseResult.Success(new VideoReference(bareId!));
        }

        var candidate = ExtractCandidate(text);
        if (candidate is null)
        {
            return UrlParseResult.Failure("未识别到链接。请粘贴形如 https://www.bilibili.com/video/BV1xx411c7mD 的地址，或直接输入 BV 号。");
        }

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return UrlParseResult.Failure("链接格式无法解析，请确认粘贴的是完整地址。");
        }

        if (!IsBilibiliHost(uri.Host))
        {
            return UrlParseResult.Failure("只支持 bilibili.com 的视频地址。");
        }

        if (IsShortLinkHost(uri.Host))
        {
            return UrlParseResult.Failure("暂不支持 b23.tv 短链，请在浏览器打开后粘贴完整视频地址。");
        }

        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !segments[0].Equals("video", StringComparison.OrdinalIgnoreCase))
        {
            return UrlParseResult.Failure("目前只支持视频页面地址（形如 /video/BV...）。");
        }

        if (!BiliVideoId.TryParse(segments[1], out var id))
        {
            return UrlParseResult.Failure("地址里的视频号无法识别，请确认其中包含 BV 号或 av 号。");
        }

        return UrlParseResult.Success(new VideoReference(id!, ParsePage(uri.Query)));
    }

    private static string? ExtractCandidate(string text)
    {
        var match = HttpUrlRegex().Match(text);
        if (match.Success)
        {
            return TrimUrlTail(match.Value);
        }

        foreach (var host in AllowedHosts)
        {
            if (text.StartsWith(host, StringComparison.OrdinalIgnoreCase)
                || text.Contains(host + "/", StringComparison.OrdinalIgnoreCase))
            {
                return "https://" + TrimUrlTail(text);
            }
        }

        return null;
    }

    private static string TrimUrlTail(string value)
    {
        var trimmed = value.TrimEnd(UrlTailTrimChars);
        return trimmed.Length == 0 ? value : trimmed;
    }

    private static bool IsBilibiliHost(string host)
    {
        foreach (var allowed in AllowedHosts)
        {
            if (host.Equals(allowed, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsShortLinkHost(string host)
        => host.Equals("b23.tv", StringComparison.OrdinalIgnoreCase)
           || host.EndsWith(".b23.tv", StringComparison.OrdinalIgnoreCase)
           || host.Equals("bili2233.cn", StringComparison.OrdinalIgnoreCase)
           || host.EndsWith(".bili2233.cn", StringComparison.OrdinalIgnoreCase);

    private static int? ParsePage(string query)
    {
        if (string.IsNullOrEmpty(query))
        {
            return null;
        }

        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 2
                && parts[0].Equals("p", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var page)
                && page > 0)
            {
                return page;
            }
        }

        return null;
    }

    [GeneratedRegex(@"https?://[^\s""'<>\)\]]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HttpUrlRegex();
}
