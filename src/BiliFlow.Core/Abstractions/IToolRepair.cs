using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>从本地或上游固定版本恢复缺失的组件。</summary>
public interface IToolRepair
{
    Task<string> RestoreAsync(ToolchainStatus status, CancellationToken cancellationToken);
}
