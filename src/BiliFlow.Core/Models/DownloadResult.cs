namespace BiliFlow.Core.Models;

/// <summary>
/// 一次下载尝试的结果。失败时携带 <see cref="AppError"/>（错误码 + 可展示文案 + 是否可重试）。
/// 取消不算失败：实现方必须抛 <see cref="OperationCanceledException"/>，由上层决定状态。
/// </summary>
/// <param name="Succeeded">是否成功。</param>
/// <param name="FilePath">成功时的最终文件路径。</param>
/// <param name="FileSizeBytes">成功时的文件大小。</param>
/// <param name="Failure">失败原因。</param>
public sealed record DownloadResult(
    bool Succeeded,
    string? FilePath,
    long? FileSizeBytes,
    AppError? Failure)
{
    /// <summary>构造成功结果。</summary>
    public static DownloadResult Success(string filePath, long? fileSizeBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return new DownloadResult(true, filePath, fileSizeBytes, null);
    }

    /// <summary>构造失败结果。</summary>
    public static DownloadResult Failed(AppError failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return new DownloadResult(false, null, null, failure);
    }
}
