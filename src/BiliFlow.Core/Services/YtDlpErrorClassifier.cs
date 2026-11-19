using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 把 yt-dlp 的失败输出归类为领域错误。yt-dlp 的退出码只有 0/1，
/// 因此必须结合 stderr 文本判断；规则按"越具体越先匹配"排列。
/// </summary>
public static class YtDlpErrorClassifier
{
    /// <summary>对一次失败的 yt-dlp 调用进行分类。</summary>
    /// <param name="exitCode">退出码。</param>
    /// <param name="standardError">标准错误。</param>
    /// <param name="standardOutput">标准输出（部分错误只出现在 stdout）。</param>
    public static AppError Classify(int exitCode, string? standardError, string? standardOutput)
    {
        if (exitCode == 0)
        {
            return AppError.Unknown;
        }

        var text = string.Concat(standardError ?? string.Empty, "\n", standardOutput ?? string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return AppError.Unknown;
        }

        if (Contains(text, "ffmpeg") && (Contains(text, "not found") || Contains(text, "not installed")))
        {
            return AppError.ToolMissingFfmpeg;
        }

        // 合并/后处理失败：yt-dlp 会打印 "ERROR: Postprocessing:" 或 "ffmpeg exited with code"。
        if (Contains(text, "Postprocessing:")
            || Contains(text, "ffmpeg exited with code")
            || Contains(text, "Conversion failed")
            || Contains(text, "Error opening output file"))
        {
            return AppError.MergeFailed;
        }

        if (Contains(text, "Requested format is not available")
            || Contains(text, "format is not available")
            || Contains(text, "No video formats found"))
        {
            return AppError.FormatUnavailable;
        }

        if (Contains(text, "HTTP Error 412") || Contains(text, "status code 412"))
        {
            return AppError.Http412;
        }

        if (Contains(text, "HTTP Error 429") || Contains(text, "status code 429"))
        {
            return AppError.Http429;
        }

        if (Contains(text, "HTTP Error 403") || Contains(text, "status code 403"))
        {
            return AppError.Http403;
        }

        if (Contains(text, "not made this video available in your country")
            || Contains(text, "not available in your country")
            || Contains(text, "geo-restricted")
            || Contains(text, "geo restricted"))
        {
            return AppError.Http403;
        }

        if (Contains(text, "HTTP Error 404")
            || Contains(text, "status code 404")
            || Contains(text, "Video unavailable")
            || Contains(text, "This video is unavailable")
            || Contains(text, "has been deleted")
            || Contains(text, "does not exist"))
        {
            return AppError.Http404;
        }

        if (Contains(text, "is only available for registered users")
            || Contains(text, "Sign in to confirm")
            || Contains(text, "members-only")
            || Contains(text, "premium members")
            || Contains(text, "need to log in")
            || Contains(text, "大会员"))
        {
            return AppError.PremiumRequired;
        }

        if (Contains(text, "is live")
            || Contains(text, "live event")
            || Contains(text, "This live event will begin")
            || Contains(text, "premieres in"))
        {
            return AppError.LiveUnsupported;
        }

        if (Contains(text, "Unsupported URL")
            || Contains(text, "no suitable InfoExtractor")
            || Contains(text, "Unable to extract")
            || Contains(text, "Unsupported"))
        {
            return AppError.Unsupported;
        }

        if (Contains(text, "timed out")
            || Contains(text, "timeout")
            || Contains(text, "Connection reset")
            || Contains(text, "Connection aborted")
            || Contains(text, "Failed to resolve")
            || Contains(text, "getaddrinfo")
            || Contains(text, "Temporary failure in name resolution")
            || Contains(text, "SSL"))
        {
            return AppError.NetworkTimeout;
        }

        if (Contains(text, "No space left") || Contains(text, "disk full"))
        {
            return AppError.DiskFull;
        }

        if (Contains(text, "Permission denied") || Contains(text, "Access is denied"))
        {
            return AppError.OutputNotWritable;
        }

        return AppError.Unknown;
    }

    private static bool Contains(string haystack, string needle)
        => haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);
}
