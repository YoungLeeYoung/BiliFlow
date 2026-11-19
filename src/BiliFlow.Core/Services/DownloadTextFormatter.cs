using System.Globalization;
using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>
/// 进度文本格式化。全部为纯函数，便于单元测试；界面只做拼接，不再自己算数值。
/// </summary>
public static class DownloadTextFormatter
{
    private const string Unknown = "未知";

    /// <summary>把字节数格式化为 <c>512 B</c> / <c>1.5 MB</c> / <c>2.31 GB</c>。</summary>
    public static string FormatBytes(long? bytes, string unknown = Unknown)
    {
        if (bytes is not { } value || value < 0)
        {
            return unknown;
        }

        if (value < 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{value} B");
        }

        var (scaled, unit) = Scale(value);
        return unit switch
        {
            "KB" => string.Create(CultureInfo.InvariantCulture, $"{scaled:F0} KB"),
            "GB" => string.Create(CultureInfo.InvariantCulture, $"{scaled:F2} GB"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{scaled:F1} {unit}"),
        };
    }

    /// <summary>把速度格式化为 <c>1.2 MB/s</c>。</summary>
    public static string FormatSpeed(double? bytesPerSecond, string unknown = Unknown)
    {
        if (bytesPerSecond is not { } value || value <= 0 || double.IsNaN(value) || double.IsInfinity(value))
        {
            return unknown;
        }

        if (value < 1024)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{value:F0} B/s");
        }

        var (scaled, unit) = Scale((long)value);
        return unit == "GB"
            ? string.Create(CultureInfo.InvariantCulture, $"{scaled:F2} GB/s")
            : string.Create(CultureInfo.InvariantCulture, $"{scaled:F1} {unit}/s");
    }

    /// <summary>把百分比格式化为 <c>42.3%</c>（未知时返回占位符）。</summary>
    public static string FormatPercent(double? percent, string unknown = "—")
        => percent is { } value && value >= 0
            ? string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(value, 0, 100):F1}%")
            : unknown;

    /// <summary>把剩余时间格式化为 <c>1:23</c> / <c>1:02:05</c>。</summary>
    public static string FormatRemaining(TimeSpan? remaining, string unknown = "--:--")
    {
        if (remaining is not { } value || value <= TimeSpan.Zero)
        {
            return unknown;
        }

        // 超过一天时退化为"天 + 小时"，避免出现 30:00:00 这类难读的文本。
        if (value.TotalDays >= 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)value.TotalDays}天{value.Hours}小时");
        }

        var totalHours = (int)value.TotalHours;
        return totalHours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{totalHours}:{value.Minutes:00}:{value.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{value.Minutes}:{value.Seconds:00}");
    }

    /// <summary>进度摘要，例如 <c>42.3% · 1.2 MB/s · 剩余 1:23</c>；未知项自动省略。</summary>
    public static string FormatSummary(DownloadProgress progress)
    {
        var parts = new List<string>(3);

        if (progress.Percent is { } percent)
        {
            parts.Add(FormatPercent(percent));
        }

        if (progress.BytesPerSecond is { } speed && speed > 0)
        {
            parts.Add(FormatSpeed(speed));
        }

        if (progress.Remaining is { } remaining && remaining > TimeSpan.Zero)
        {
            parts.Add("剩余 " + FormatRemaining(remaining));
        }

        return parts.Count == 0 ? "准备中…" : string.Join(" · ", parts);
    }

    /// <summary>已下载 / 总量，例如 <c>12.5 MB / 30.0 MB</c>。</summary>
    public static string FormatBytePair(long? downloaded, long? total)
        => downloaded is null && total is null
            ? Unknown
            : string.Create(CultureInfo.InvariantCulture, $"{FormatBytes(downloaded)} / {FormatBytes(total)}");

    private static (double Scaled, string Unit) Scale(long bytes)
    {
        double value = bytes;
        var unitIndex = 0;
        string[] units = ["B", "KB", "MB", "GB", "TB"];

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return (value, units[unitIndex]);
    }
}
