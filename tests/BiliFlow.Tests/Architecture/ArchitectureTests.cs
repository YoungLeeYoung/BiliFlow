using System.Text;
using Shouldly;

namespace BiliFlow.Tests.Architecture;

/// <summary>
/// 分层依赖的可执行约束。这些测试直接扫描源码文本，
/// 任何"绕过接口直接调用实现"的改动都会让构建失败，而不是只在代码评审时被发现。
/// 扫描时忽略注释行，避免文档说明本身触发误报。
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Theory]
    [InlineData("src/BiliFlow.App")]
    [InlineData("src/BiliFlow.Core")]
    public void UpperLayers_MustNotUseProcessApiDirectly(string relativeDirectory)
    {
        string[] forbiddenTokens =
        [
            "System.Diagnostics.Process",
            "new Process(",
            "Process.Start(",
            "Process.GetProcess",
        ];

        foreach (var file in SourceFiles(relativeDirectory))
        {
            var code = CodeOnly(File.ReadAllText(file));

            foreach (var token in forbiddenTokens)
            {
                code.Contains(token, StringComparison.Ordinal)
                    .ShouldBeFalse($"{Relative(file)} 不允许直接调用进程 API（命中 {token}），进程调用必须走 Infrastructure 的 IProcessRunner。");
            }
        }
    }

    [Fact]
    public void Core_MustNotDependOnUiDatabaseOrLogging()
    {
        string[] forbidden =
        [
            "Avalonia",
            "Microsoft.EntityFrameworkCore",
            "Microsoft.Data.Sqlite",
            "Serilog",
            "Microsoft.Extensions.Logging",
            "Microsoft.Extensions.DependencyInjection",
        ];

        foreach (var file in SourceFiles("src/BiliFlow.Core"))
        {
            var code = CodeOnly(File.ReadAllText(file));

            foreach (var token in forbidden)
            {
                code.Contains(token, StringComparison.Ordinal)
                    .ShouldBeFalse($"{Relative(file)} 引用了 {token}；Core 层只允许依赖 BCL。");
            }
        }
    }

    [Fact]
    public void App_MustReferenceInfrastructureOnlyInCompositionRoot()
    {
        foreach (var file in SourceFiles("src/BiliFlow.App"))
        {
            if (string.Equals(Path.GetFileName(file), "Program.cs", StringComparison.Ordinal))
            {
                continue;
            }

            CodeOnly(File.ReadAllText(file))
                .Contains("BiliFlow.Infrastructure", StringComparison.Ordinal)
                .ShouldBeFalse($"{Relative(file)} 不应依赖 Infrastructure 具体实现（组合根 Program.cs 除外）。");
        }
    }

    [Fact]
    public void Infrastructure_MustNotDependOnAvalonia()
    {
        foreach (var file in SourceFiles("src/BiliFlow.Infrastructure"))
        {
            CodeOnly(File.ReadAllText(file))
                .Contains("Avalonia", StringComparison.Ordinal)
                .ShouldBeFalse($"{Relative(file)} 不应引用 Avalonia；UI 依赖只能存在于 App 层。");
        }
    }

    [Fact]
    public void NoLayer_BuildsCommandLineStrings()
    {
        // 禁止 ProcessStartInfo.Arguments：参数只能通过 ArgumentList 传递。
        foreach (var directory in new[] { "src/BiliFlow.App", "src/BiliFlow.Core", "src/BiliFlow.Infrastructure" })
        {
            foreach (var file in SourceFiles(directory))
            {
                CodeOnly(File.ReadAllText(file))
                    .Contains("ProcessStartInfo.Arguments", StringComparison.Ordinal)
                    .ShouldBeFalse($"{Relative(file)} 不允许拼接命令行字符串。");
            }
        }
    }

    private static IEnumerable<string> SourceFiles(string relativeDirectory)
    {
        var directory = Path.Combine(RepositoryRoot, relativeDirectory.Replace('/', Path.DirectorySeparatorChar));
        Directory.Exists(directory).ShouldBeTrue($"未找到源码目录：{directory}");

        return Directory
            .EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                           && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    /// <summary>去掉整行注释，只保留代码行。</summary>
    private static string CodeOnly(string text)
    {
        var builder = new StringBuilder(text.Length);

        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("//", StringComparison.Ordinal)
                || trimmed.StartsWith("/*", StringComparison.Ordinal)
                || trimmed.StartsWith('*'))
            {
                continue;
            }

            builder.Append(line).Append('\n');
        }

        return builder.ToString();
    }

    private static string Relative(string file) => Path.GetRelativePath(RepositoryRoot, file);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BiliFlow.slnx"))
                || File.Exists(Path.Combine(directory.FullName, "BiliFlow.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"未能从 {AppContext.BaseDirectory} 向上找到解决方案根目录。");
    }
}
