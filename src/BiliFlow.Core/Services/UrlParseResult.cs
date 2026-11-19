using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 链接解析结果，三种形态互斥：
/// 直接得到视频引用（<see cref="Reference"/>）、需要跳转解析的短链（<see cref="ShortLink"/>）、失败（<see cref="Error"/>）。
/// </summary>
public sealed record UrlParseResult
{
    private UrlParseResult(VideoReference? reference, Uri? shortLink, string? error)
    {
        Reference = reference;
        ShortLink = shortLink;
        Error = error;
    }

    /// <summary>解析出的视频引用。</summary>
    public VideoReference? Reference { get; }

    /// <summary>需要跟随跳转的短链（b23.tv 等）。</summary>
    public Uri? ShortLink { get; }

    /// <summary>失败原因（面向用户的中文文案）。</summary>
    public string? Error { get; }

    /// <summary>是否已得到视频引用。</summary>
    public bool Succeeded => Reference is not null;

    /// <summary>是否还需要跟随短链跳转。</summary>
    public bool RequiresShortLinkResolution => ShortLink is not null;

    /// <summary>是否失败。</summary>
    public bool Failed => Error is not null;

    /// <summary>构造成功结果。</summary>
    public static UrlParseResult Success(VideoReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return new UrlParseResult(reference, null, null);
    }

    /// <summary>构造"需要跳转解析的短链"结果。</summary>
    public static UrlParseResult ShortLinkFound(Uri shortLink)
    {
        ArgumentNullException.ThrowIfNull(shortLink);
        return new UrlParseResult(null, shortLink, null);
    }

    /// <summary>构造失败结果。</summary>
    public static UrlParseResult Failure(string error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        return new UrlParseResult(null, null, error);
    }
}
