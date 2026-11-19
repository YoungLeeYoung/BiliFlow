using BiliFlow.Core.Abstractions;

namespace BiliFlow.Tests.Fakes;

/// <summary>把全部路径指向临时目录的测试替身。</summary>
internal sealed class TestAppPaths : IAppPaths
{
    public TestAppPaths(string root)
    {
        Root = root;
        SettingsFile = Path.Combine(root, "settings.json");
        DataDirectory = Path.Combine(root, "data");
        LogsDirectory = Path.Combine(root, "logs");
        TempDirectory = Path.Combine(root, "tmp");
        CoverCacheDirectory = Path.Combine(root, "cache", "covers");
        ToolsDirectory = Path.Combine(root, "tools");
        DefaultDownloadDirectory = Path.Combine(root, "default-downloads");
    }

    public string Root { get; }

    public string SettingsFile { get; }

    public string DataDirectory { get; }

    public string LogsDirectory { get; }

    public string TempDirectory { get; }

    public string CoverCacheDirectory { get; }

    public string ToolsDirectory { get; }

    public string DefaultDownloadDirectory { get; }
}
