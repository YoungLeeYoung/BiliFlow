namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 可执行文件的搜索目录（PATH 与常见安装位置）。
/// 独立成抽象是为了让"找不到工具"这类分支可测试，而不是在测试里改动进程级环境变量。
/// </summary>
public interface IExecutableSearchPaths
{
    /// <summary>按优先级排列的搜索目录（已去重）。</summary>
    IReadOnlyList<string> Directories { get; }
}
