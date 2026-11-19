using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Download;

/// <summary>
/// 下载目录校验：绝对路径、可创建、可写、剩余空间。
/// 可写性用"真的写一个临时文件再删除"验证，比只看 ACL 更接近实际结果。
/// </summary>
public sealed class OutputDirectoryValidator : IOutputDirectoryValidator
{
    private readonly ILogger<OutputDirectoryValidator> _logger;

    /// <summary>创建实例。</summary>
    public OutputDirectoryValidator(ILogger<OutputDirectoryValidator> logger) => _logger = logger;

    /// <inheritdoc />
    public OutputDirectoryCheck Validate(string directory, long? requiredBytes)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return OutputDirectoryCheck.Fail(
                AppError.OutputNotWritable with { UserMessage = "请先选择下载目录。" });
        }

        if (!Path.IsPathFullyQualified(directory))
        {
            return OutputDirectoryCheck.Fail(
                AppError.OutputNotWritable with { UserMessage = "下载目录必须是绝对路径。" });
        }

        try
        {
            var fullPath = Path.GetFullPath(directory);

            if (directory.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                return OutputDirectoryCheck.Fail(
                    AppError.OutputNotWritable with { UserMessage = "下载目录包含非法字符。" });
            }

            if (Directory.Exists(fullPath))
            {
                if (!VerifyWritable(fullPath))
                {
                    return OutputDirectoryCheck.Fail(
                        AppError.OutputNotWritable with { UserMessage = "没有写入该目录的权限，请更换目录。" });
                }
            }
            else
            {
                var parent = FindExistingAncestor(fullPath);
                if (parent is null)
                {
                    return OutputDirectoryCheck.Fail(
                        AppError.OutputNotWritable with { UserMessage = "下载目录的上级目录不存在，请重新选择。" });
                }

                if (!VerifyWritable(parent))
                {
                    return OutputDirectoryCheck.Fail(
                        AppError.OutputNotWritable with { UserMessage = "无法在下级目录创建下载目录，请更换位置。" });
                }
            }

            if (requiredBytes is { } required && required > 0)
            {
                var free = GetAvailableFreeSpace(fullPath);
                if (free is { } available && available < required)
                {
                    return OutputDirectoryCheck.Fail(AppError.DiskFull with
                    {
                        UserMessage = $"磁盘空间不足：本次预计需要 {DownloadTextFormatter.FormatBytes(required)}，" +
                                      $"当前可用 {DownloadTextFormatter.FormatBytes(available)}。",
                    });
                }
            }

            return OutputDirectoryCheck.Ok;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning(ex, "校验下载目录失败：{Directory}", directory);
            return OutputDirectoryCheck.Fail(
                AppError.OutputNotWritable with { UserMessage = "下载目录不可用：" + ex.Message });
        }
    }

    /// <summary>写入并删除一个探测文件，确认目录真的可写。</summary>
    private static bool VerifyWritable(string directory)
    {
        var probePath = Path.Combine(directory, $".biliflow-write-{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = new FileStream(
                       probePath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 1,
                       FileOptions.DeleteOnClose))
            {
                stream.WriteByte(0);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? FindExistingAncestor(string path)
    {
        var probe = path;

        while (!string.IsNullOrEmpty(probe))
        {
            if (Directory.Exists(probe))
            {
                return probe;
            }

            var parent = Path.GetDirectoryName(probe);
            if (string.IsNullOrEmpty(parent) || string.Equals(parent, probe, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            probe = parent;
        }

        return null;
    }

    /// <summary>可用空间；网络路径等无法判断的情况返回空（不做失败判定）。</summary>
    private static long? GetAvailableFreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root))
            {
                return null;
            }

            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
