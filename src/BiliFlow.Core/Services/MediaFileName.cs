using System.Globalization;
using System.Text.RegularExpressions;
using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>只生成单个文件名。先替换白名单字段，再清理 Windows 保留字符和 yt-dlp 模板语法。</summary>
public static partial class MediaFileName
{
    public static string? Stem(DownloadSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var pattern = spec.Extras.NameTemplate?.Trim();
        if (string.IsNullOrEmpty(pattern) && spec.Container is not (OutputContainer.Mp3 or OutputContainer.M4a))
        {
            return null;
        }

        var page = (spec.PageIndex ?? 1).ToString("D3", CultureInfo.InvariantCulture);
        var name = Token().Replace(string.IsNullOrEmpty(pattern) ? "{title}" : pattern, match => match.Value switch
        {
            "{title}" => spec.Title,
            "{uploader}" => spec.UploaderName ?? "未知UP主",
            "{page}" => page,
            "{partTitle}" => spec.PartTitle ?? spec.Title,
            "{quality}" => spec.Quality.Label,
            _ => match.Value,
        });

        name = Invalid().Replace(name, "_").Trim(' ', '.');
        name = name.TrimStart('-').Trim();
        if (name.Length > 100)
        {
            name = name[..(char.IsHighSurrogate(name[99]) ? 99 : 100)].TrimEnd(' ', '.');
        }

        var suffix = spec.IsMultiPart ? "_p" + page : string.Empty;
        // 分开转码中间文件，避免 MP3 提取过程复用或删除已保存的 M4A。
        var audio = spec.Container switch
        {
            OutputContainer.Mp3 => " - MP3",
            OutputContainer.M4a => " - M4A",
            _ => string.Empty,
        };
        return $"{(name.Length == 0 ? "视频" : name)}{audio} [{spec.Reference.VideoId.Value}{suffix}]";
    }

    [GeneratedRegex(@"\{(?:title|uploader|page|partTitle|quality)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Token();

    [GeneratedRegex("""[\x00-\x1f<>:"/\\|?*%]+""", RegexOptions.CultureInvariant)]
    private static partial Regex Invalid();
}
