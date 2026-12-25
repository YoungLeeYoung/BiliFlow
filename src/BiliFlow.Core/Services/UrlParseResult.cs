using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 视频、短链、合集或错误。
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

    public Uri? CollectionUrl { get; private init; }

    public string? TargetUrl => Reference?.CanonicalUrl ?? ShortLink?.AbsoluteUri ?? CollectionUrl?.AbsoluteUri;

    public static UrlParseResult Collection(Uri url)
        => new(null, null, null) { CollectionUrl = url };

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
