using BiliFlow.Core.Abstractions;

namespace BiliFlow.Infrastructure.Toolchain;

/// <summary>系统级搜索目录：PATH + winget/scoop/Chocolatey 的常见 shim 目录。</summary>
public sealed class SystemExecutableSearchPaths : IExecutableSearchPaths
{
    /// <summary>创建实例并解析一次目录列表（进程生命周期内 PATH 不会变化）。</summary>
    public SystemExecutableSearchPaths()
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var directories = new List<string>();
        var seen = new HashSet<string>(comparer);

        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var entry in pathVariable.Split(
                     Path.PathSeparator,
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (seen.Add(entry))
            {
                directories.Add(entry);
            }
        }

        foreach (var known in KnownDirectories())
        {
            if (!string.IsNullOrWhiteSpace(known) && seen.Add(known))
            {
                directories.Add(known);
            }
        }

        Directories = directories;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Directories { get; }

    private static IEnumerable<string> KnownDirectories()
    {
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WinGet",
            "Links");

        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "scoop",
            "shims");

        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "chocolatey",
            "bin");
    }
}
