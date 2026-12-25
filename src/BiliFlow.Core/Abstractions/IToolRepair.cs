namespace BiliFlow.Core.Abstractions;

/// <summary>从本地已知发行文件恢复缺失的组件。</summary>
public interface IToolRepair
{
    Task<string> RestoreAsync(CancellationToken cancellationToken);
}
