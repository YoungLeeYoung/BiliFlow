using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>链接解析结果：成功时携带 <see cref="Reference"/>，失败时携带面向用户的 <see cref="Error"/>。</summary>
public sealed record UrlParseResult(VideoReference? Reference, string? Error)
{
    /// <summary>是否解析成功。</summary>
    public bool Succeeded => Reference is not null;

    /// <summary>构造成功结果。</summary>
    public static UrlParseResult Success(VideoReference reference) => new(reference, null);

    /// <summary>构造失败结果。</summary>
    public static UrlParseResult Failure(string error) => new(null, error);
}
