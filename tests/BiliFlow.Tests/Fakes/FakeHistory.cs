using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;

namespace BiliFlow.Tests.Fakes;

/// <summary>历史写入替身：记录每次开始/结束调用，便于断言队列的历史联动。</summary>
internal sealed class FakeDownloadJournal : IDownloadJournal
{
    private int _nextId = 1;

    /// <summary>尝试开始记录：任务标题、尝试序号。</summary>
    public List<(string Title, int Attempt)> Begins { get; } = [];

    /// <summary>尝试结束记录。</summary>
    public List<(string Title, int Attempt, DownloadOutcome Outcome, AppError? Failure)> Completions { get; } = [];

    /// <summary>是否让写入抛异常（验证"历史失败不影响下载"）。</summary>
    public bool ThrowOnWrite { get; set; }

    public Task<Guid> BeginAttemptAsync(
        DownloadSpec spec,
        int attemptNumber,
        DateTimeOffset startedAt,
        Guid? itemId = null,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnWrite)
        {
            throw new InvalidOperationException("历史写入失败（测试注入）");
        }

        Begins.Add((spec.Title, attemptNumber));

        var id = itemId ?? Guid.Parse($"00000000-0000-0000-0000-{_nextId++:000000000000}");

        if (itemId is null)
        {
            LastItemId = id;
        }

        return Task.FromResult(id);
    }

    /// <summary>最近一次新建的记录 ID。</summary>
    public Guid LastItemId { get; private set; }

    public Task CompleteAttemptAsync(
        Guid itemId,
        int attemptNumber,
        DownloadOutcome outcome,
        string? filePath,
        long? fileSizeBytes,
        AppError? failure,
        DateTimeOffset finishedAt,
        CancellationToken cancellationToken = default)
    {
        if (ThrowOnWrite)
        {
            throw new InvalidOperationException("历史写入失败（测试注入）");
        }

        Completions.Add(($"item-{itemId:N}", attemptNumber, outcome, failure));
        return Task.CompletedTask;
    }
}

/// <summary>历史仓储替身：内存列表 + 简单过滤，供历史页测试使用。</summary>
internal sealed class FakeHistoryRepository : IDownloadHistoryRepository
{
    /// <summary>内存中的记录。</summary>
    public List<DownloadHistoryEntry> Entries { get; } = [];

    /// <summary>被要求删除的记录（含是否删文件）。</summary>
    public List<(Guid Id, bool DeleteFile)> Deletions { get; } = [];

    /// <summary>是否让查询抛异常。</summary>
    public bool ThrowOnQuery { get; set; }

    /// <summary>删除是否返回成功。</summary>
    public bool DeleteResult { get; set; } = true;

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<int> RepairInterruptedAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

    public Task<PagedResult<DownloadHistoryEntry>> QueryAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        if (ThrowOnQuery)
        {
            throw new InvalidOperationException("查询失败（测试注入）");
        }

        ArgumentNullException.ThrowIfNull(query);

        var rows = Entries.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            var keyword = query.SearchText.Trim();
            rows = rows.Where(entry =>
                entry.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || (entry.UploaderName?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        if (query.Outcome is { } outcome)
        {
            rows = rows.Where(entry => entry.Outcome == outcome);
        }

        var filtered = rows.OrderByDescending(entry => entry.CreatedAt).ToList();
        var page = filtered
            .Skip((query.SafePage - 1) * query.SafePageSize)
            .Take(query.SafePageSize)
            .ToList();

        return Task.FromResult(new PagedResult<DownloadHistoryEntry>(page, filtered.Count, query.SafePage, query.SafePageSize));
    }

    public Task<DownloadHistoryEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Entries.FirstOrDefault(entry => entry.Id == id));

    public Task<HistorySummary> GetSummaryAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(new HistorySummary(
            Entries.Count,
            Entries.Count(entry => entry.Outcome == DownloadOutcome.Completed),
            Entries.Count(entry => entry.Outcome == DownloadOutcome.Failed),
            Entries.Count(entry => entry.Outcome == DownloadOutcome.Canceled),
            Entries.Count(entry => entry.Outcome == DownloadOutcome.Interrupted),
            Entries.Where(entry => entry.Outcome == DownloadOutcome.Completed).Sum(entry => entry.FileSizeBytes ?? 0)));

    public Task<bool> DeleteAsync(Guid id, bool deleteFile, CancellationToken cancellationToken = default)
    {
        Deletions.Add((id, deleteFile));

        if (DeleteResult)
        {
            Entries.RemoveAll(entry => entry.Id == id);
        }

        return Task.FromResult(DeleteResult);
    }
}
