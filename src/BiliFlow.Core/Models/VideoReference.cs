namespace BiliFlow.Core.Models;

/// <summary>视频引用：一个视频标识，外加可选的分 P 序号（1 基，null 表示未指定）。</summary>
public sealed record VideoReference(BiliVideoId VideoId, int? Page = null)
{
    /// <summary>规范化的视频页面地址。</summary>
    public string CanonicalUrl => VideoId.CanonicalUrl(Page);
}
