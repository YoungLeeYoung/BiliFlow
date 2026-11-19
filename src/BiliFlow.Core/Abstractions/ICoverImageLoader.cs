namespace BiliFlow.Core.Abstractions;

/// <summary>下载封面图片。失败时返回 <c>null</c> —— 封面只是展示信息，不应让整个探测失败。</summary>
public interface ICoverImageLoader
{
    /// <summary>下载封面字节（已限制大小与超时）；失败返回 <c>null</c>。</summary>
    Task<byte[]?> LoadAsync(Uri coverUri, CancellationToken cancellationToken = default);
}
