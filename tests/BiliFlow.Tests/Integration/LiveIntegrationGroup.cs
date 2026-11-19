namespace BiliFlow.Tests.Integration;

/// <summary>
/// 联机测试共享同一个集合：它们会启动真实进程、占用真实网络与磁盘，
/// 并且有"取消后不应残留进程"这类全局进程快照断言，必须串行执行。
/// 未找到 yt-dlp / FFmpeg 或没有网络时，这些用例自身会直接返回。
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LiveIntegrationGroup
{
    /// <summary>集合名。</summary>
    public const string Name = "Live integration";
}
