namespace BiliFlow.Core.Models;

/// <summary>分 P 信息（多 P 视频的一个分集）。</summary>
/// <param name="Page">分 P 序号，从 1 开始。</param>
/// <param name="Title">分 P 标题。</param>
/// <param name="Duration">时长；未知时为空。</param>
public sealed record VideoPart(int Page, string Title, TimeSpan? Duration)
{
    /// <summary>序号占位文本，例如 <c>P3</c>。</summary>
    public string PageLabel => $"P{Page}";

    /// <summary>
    /// 列表展示文本，例如 <c>P3 标题</c>。
    /// 分 P 标题未知时（yt-dlp 的列表条目不含标题）只显示序号，避免出现 <c>P3 P3</c>。
    /// </summary>
    public string DisplayText => string.IsNullOrWhiteSpace(Title)
        || string.Equals(Title, PageLabel, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Title, $"{Page}", StringComparison.Ordinal)
            ? PageLabel
            : $"{PageLabel} {Title}";

    /// <summary>时长展示文本，未知时返回 <c>--:--</c>。</summary>
    public string DurationText => Duration is null
        ? "--:--"
        : Duration.Value.TotalHours >= 1
            ? Duration.Value.ToString(@"h\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture)
            : Duration.Value.ToString(@"m\:ss", System.Globalization.CultureInfo.InvariantCulture);
}
