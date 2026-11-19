namespace BiliFlow.Core.Models;

/// <summary>
/// 规范化后的视频标识（值对象）。创建后不可变，等值比较按 <see cref="Value"/> 与 <see cref="Kind"/>。
/// </summary>
public sealed record BiliVideoId
{
    private const string BvPrefix = "BV";
    private const string AvPrefix = "av";
    private const int BvTotalLength = 12;

    private BiliVideoId(string value, BiliIdKind kind)
    {
        Value = value;
        Kind = kind;
    }

    /// <summary>规范化后的标识文本：BV 号保留原大小写，av 号统一为小写前缀。</summary>
    public string Value { get; }

    /// <summary>标识类型。</summary>
    public BiliIdKind Kind { get; }

    /// <summary>
    /// 解析 BV 号或 av 号。允许首尾空白；BV 前缀必须为大写 <c>BV</c>，av 前缀大小写不敏感。
    /// </summary>
    public static bool TryParse(string? text, out BiliVideoId? id)
    {
        id = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var candidate = text.Trim();

        // 前缀大小写不敏感（用户常手打小写 bv），但 BV 号主体区分大小写，必须原样保留。
        if (candidate.Length == BvTotalLength
            && candidate.StartsWith(BvPrefix, StringComparison.OrdinalIgnoreCase)
            && IsAsciiLetterOrDigit(candidate.AsSpan(BvPrefix.Length)))
        {
            id = new BiliVideoId(BvPrefix + candidate[BvPrefix.Length..], BiliIdKind.Bv);
            return true;
        }

        if (candidate.Length > AvPrefix.Length
            && candidate.StartsWith(AvPrefix, StringComparison.OrdinalIgnoreCase)
            && IsAsciiDigits(candidate.AsSpan(AvPrefix.Length)))
        {
            id = new BiliVideoId(AvPrefix + candidate[AvPrefix.Length..], BiliIdKind.Av);
            return true;
        }

        return false;
    }

    /// <summary>规范化的视频页面地址；<paramref name="page"/> 大于 1 时附带 <c>?p=</c>。</summary>
    public string CanonicalUrl(int? page = null)
        => page is > 1
            ? string.Concat("https://www.bilibili.com/video/", Value, "?p=", page.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
            : "https://www.bilibili.com/video/" + Value;

    /// <inheritdoc />
    public override string ToString() => Value;

    private static bool IsAsciiLetterOrDigit(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (!IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiDigits(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiLetterOrDigit(char c)
        => c is (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
}
