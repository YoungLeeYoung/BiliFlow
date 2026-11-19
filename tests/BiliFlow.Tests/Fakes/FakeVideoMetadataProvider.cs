using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;

namespace BiliFlow.Tests.Fakes;

/// <summary>按预设结果返回元数据的替身；未预设时抛出，避免"空实现"悄悄通过测试。</summary>
internal sealed class FakeVideoMetadataProvider : IVideoMetadataProvider
{
    public VideoMetadata? Next { get; set; }

    public BiliFlow.Core.BiliFlowException? Failure { get; set; }

    public List<string> RequestedUrls { get; } = [];

    public Task<VideoMetadata> ProbeAsync(VideoReference reference, CancellationToken cancellationToken = default)
        => ProbeUrlAsync(reference.CanonicalUrl, cancellationToken);

    public Task<VideoMetadata> ProbeUrlAsync(string url, CancellationToken cancellationToken = default)
    {
        RequestedUrls.Add(url);

        if (Failure is not null)
        {
            return Task.FromException<VideoMetadata>(Failure);
        }

        return Next is null
            ? Task.FromException<VideoMetadata>(new InvalidOperationException("测试未设置 FakeVideoMetadataProvider.Next"))
            : Task.FromResult(Next);
    }
}

/// <summary>返回固定封面字节的替身。</summary>
internal sealed class FakeCoverImageLoader : ICoverImageLoader
{
    public byte[]? Bytes { get; set; } = [1, 2, 3, 4];

    public List<Uri> Requested { get; } = [];

    public Task<byte[]?> LoadAsync(Uri coverUri, CancellationToken cancellationToken = default)
    {
        Requested.Add(coverUri);
        return Task.FromResult(Bytes);
    }
}
