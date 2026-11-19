using BiliFlow.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Media;

/// <summary>
/// 用 <see cref="HttpClient"/> 下载封面。B 站图床有防盗链，因此统一带上 Referer；
/// 图片只是装饰，任何失败都降级为"不显示封面"。
/// </summary>
public sealed class HttpCoverImageLoader : ICoverImageLoader
{
    /// <summary>封面大小上限：超过则放弃（避免下载动画封面之类的大文件）。</summary>
    private const long MaxCoverBytes = 8L * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly ILogger<HttpCoverImageLoader> _logger;

    /// <summary>创建实例。</summary>
    public HttpCoverImageLoader(HttpClient http, ILogger<HttpCoverImageLoader> logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<byte[]?> LoadAsync(Uri coverUri, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(coverUri);

        if (coverUri.Scheme != Uri.UriSchemeHttp && coverUri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, coverUri);
            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogDebug("封面下载失败：HTTP {StatusCode} {Uri}", (int)response.StatusCode, coverUri);
                return null;
            }

            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength is > MaxCoverBytes)
            {
                _logger.LogDebug("封面过大（{Bytes} 字节），跳过：{Uri}", contentLength, coverUri);
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;

            while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxCoverBytes)
                {
                    _logger.LogDebug("封面超过上限，已放弃：{Uri}", coverUri);
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug("封面下载超时：{Uri}", coverUri);
            return null;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogDebug("封面下载出错：{Uri}（{Reason}）", coverUri, ex.Message);
            return null;
        }
    }
}
