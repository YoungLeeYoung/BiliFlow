using System.Globalization;
using System.Text.RegularExpressions;

namespace BiliFlow.Core.Services;

/// <summary>
/// 规范化 yt-dlp 返回的分 P 标题与分 P 编号。
/// yt-dlp 对 B 站分 P 的标题形如 <c>【视频标题】 p02 分P标题</c>，直接显示会与视频标题重复。
/// </summary>
public static partial class PartTitleNormalizer
{
    /// <summary>去掉视频标题前缀与 <c>pNN</c> 前缀；结果为空时回退为 <c>PN</c>。</summary>
    public static string Normalize(string? videoTitle, string? partTitle, int page)
    {
        var fallback = string.Create(CultureInfo.InvariantCulture, $"P{page}");

        if (string.IsNullOrWhiteSpace(partTitle))
        {
            return fallback;
        }

        var value = partTitle.Trim();

        if (!string.IsNullOrWhiteSpace(videoTitle))
        {
            var video = videoTitle.Trim();
            if (value.StartsWith(video, StringComparison.Ordinal))
            {
                value = value[video.Length..];
            }
        }

        value = PartPrefixRegex().Replace(value, string.Empty);
        value = value.Trim(' ', '-', '–', '—', '·', '|', ':', '：', '_');

        return value.Length == 0 ? fallback : value;
    }

    /// <summary>
    /// 解析 yt-dlp 的分 P 标识，例如 <c>BV17x411w7KC_p2</c>。
    /// 普通视频号也能解析（此时分 P 号为 1）。
    /// </summary>
    public static bool TryParsePartId(string? value, out string? videoId, out int page)
    {
        videoId = null;
        page = 1;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var candidate = value.Trim();
        var separator = candidate.IndexOf('_', StringComparison.Ordinal);

        if (separator > 0)
        {
            var suffix = candidate[(separator + 1)..];
            candidate = candidate[..separator];

            if (suffix.Length > 1
                && (suffix[0] == 'p' || suffix[0] == 'P')
                && int.TryParse(suffix[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedPage)
                && parsedPage > 0)
            {
                page = parsedPage;
            }
            else
            {
                return false;
            }
        }

        videoId = candidate;
        return true;
    }

    [GeneratedRegex(@"^\s*p\d+\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PartPrefixRegex();
}
