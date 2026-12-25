namespace BiliFlow.Core.Models;

/// <summary>按任务保存的附属文件与文件名设置，空模板保留 yt-dlp 默认标题规则。</summary>
public sealed record MediaExtras(
    bool Subtitles = false,
    bool Cover = false,
    bool Danmaku = false,
    string? NameTemplate = null);
