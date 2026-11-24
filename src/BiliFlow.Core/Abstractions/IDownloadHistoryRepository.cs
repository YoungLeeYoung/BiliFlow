using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>下载历史仓储：建库、启动修复、分页检索、统计与删除。</summary>
public interface IDownloadHistoryRepository
{
    /// <summary>确保库与表存在（幂等），并完成启动修复。应用启动时调用一次。</summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>把上次没跑完的记录标记为"已中断"，返回受影响条数。</summary>
    Task<int> RepairInterruptedAsync(CancellationToken cancellationToken = default);

    /// <summary>分页检索（按创建时间倒序）。</summary>
    Task<PagedResult<DownloadHistoryEntry>> QueryAsync(HistoryQuery query, CancellationToken cancellationToken = default);

    /// <summary>按 ID 取单条记录。</summary>
    Task<DownloadHistoryEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>统计各结果数量与已完成总字节。</summary>
    Task<HistorySummary> GetSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>删除一条记录（级联删除其尝试记录）；<paramref name="deleteFile"/> 为真时同时删除磁盘文件。</summary>
    Task<bool> DeleteAsync(Guid id, bool deleteFile, CancellationToken cancellationToken = default);
}
