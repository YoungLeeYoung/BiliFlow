namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 应用运行期路径。所有路径均为绝对路径；实现方负责在启动时创建目录。
/// </summary>
public interface IAppPaths
{
    /// <summary>设置文件（<c>%APPDATA%\BiliFlow\settings.json</c>）。</summary>
    string SettingsFile { get; }

    /// <summary>数据库与运行期数据目录（<c>%LOCALAPPDATA%\BiliFlow\data</c>）。</summary>
    string DataDirectory { get; }

    /// <summary>日志目录。</summary>
    string LogsDirectory { get; }

    /// <summary>每任务临时目录的父目录。</summary>
    string TempDirectory { get; }

    /// <summary>封面缓存目录。</summary>
    string CoverCacheDirectory { get; }

    /// <summary>可选的内置工具（yt-dlp / ffmpeg）目录。</summary>
    string ToolsDirectory { get; }

    /// <summary>默认下载目录（用户视频目录下的 BiliFlow 子目录）。</summary>
    string DefaultDownloadDirectory { get; }
}
