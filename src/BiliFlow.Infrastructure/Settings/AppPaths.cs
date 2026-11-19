using BiliFlow.Core.Abstractions;

namespace BiliFlow.Infrastructure.Settings;

/// <summary>
/// 基于 Windows 已知文件夹的运行期路径。
/// 设置放 Roaming（便于随用户配置漫游），数据/日志/缓存放 Local（体积大、机器相关）。
/// </summary>
public sealed class AppPaths : IAppPaths
{
    private readonly string[] _directories;

    /// <summary>按当前用户解析全部路径。</summary>
    public AppPaths()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);

        if (string.IsNullOrEmpty(videos))
        {
            videos = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        var localRoot = Path.Combine(localAppData, "BiliFlow");
        var roamingRoot = Path.Combine(roamingAppData, "BiliFlow");

        SettingsFile = Path.Combine(roamingRoot, "settings.json");
        DataDirectory = Path.Combine(localRoot, "data");
        LogsDirectory = Path.Combine(localRoot, "logs");
        TempDirectory = Path.Combine(localRoot, "tmp");
        CoverCacheDirectory = Path.Combine(localRoot, "cache", "covers");
        ToolsDirectory = Path.Combine(localRoot, "tools");
        DefaultDownloadDirectory = Path.Combine(videos, "BiliFlow");

        _directories =
        [
            roamingRoot,
            DataDirectory,
            LogsDirectory,
            TempDirectory,
            CoverCacheDirectory,
            ToolsDirectory,
        ];
    }

    /// <inheritdoc />
    public string SettingsFile { get; }

    /// <inheritdoc />
    public string DataDirectory { get; }

    /// <inheritdoc />
    public string LogsDirectory { get; }

    /// <inheritdoc />
    public string TempDirectory { get; }

    /// <inheritdoc />
    public string CoverCacheDirectory { get; }

    /// <inheritdoc />
    public string ToolsDirectory { get; }

    /// <inheritdoc />
    public string DefaultDownloadDirectory { get; }

    /// <summary>创建应用所需的全部目录（幂等）。下载目录不在此创建：它由用户设置决定，在真正下载前校验。</summary>
    public void EnsureDirectories()
    {
        foreach (var directory in _directories)
        {
            Directory.CreateDirectory(directory);
        }
    }
}
