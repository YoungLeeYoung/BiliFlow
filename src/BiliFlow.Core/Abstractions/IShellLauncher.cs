namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 打开系统文件管理器。界面不能直接使用进程 API，因此这里的实现放在基础设施层。
/// </summary>
public interface IShellLauncher
{
    /// <summary>在资源管理器中打开目录；失败只记日志，不抛异常。</summary>
    void OpenDirectory(string directory);
}
