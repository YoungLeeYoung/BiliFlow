using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Data;

/// <summary>
/// SQLite 历史仓储，同时实现 <see cref="IDownloadJournal"/>（队列写入）与
/// <see cref="IDownloadHistoryRepository"/>（界面检索）。
/// <para>
/// 并发策略：短生命周期 <see cref="BiliFlowDbContext"/> + 写入信号量串行化，
/// 因为 SQLite 是单写者，串行化可以从根上避免 "database is locked"。
/// 写入失败一律只记日志，绝不影响下载本身。
/// </para>
/// </summary>
public sealed class SqliteDownloadHistoryRepository : IDownloadHistoryRepository, IDownloadJournal, IDisposable
{
    private readonly IDbContextFactory<BiliFlowDbContext> _factory;
    private readonly SqliteSchemaMigrator _migrator;
    private readonly ILogger<SqliteDownloadHistoryRepository> _logger;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly SemaphoreSlim _initGate = new(1, 1);

    private volatile bool _initialized;
    private bool _disposed;

    /// <summary>释放写入/初始化信号量（重复调用安全）。</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _writeGate.Dispose();
        _initGate.Dispose();
    }

    /// <summary>创建仓储。</summary>
    public SqliteDownloadHistoryRepository(
        IDbContextFactory<BiliFlowDbContext> factory,
        SqliteSchemaMigrator migrator,
        ILogger<SqliteDownloadHistoryRepository> logger)
    {
        _factory = factory;
        _migrator = migrator;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _initGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_initialized)
            {
                return;
            }

            await _migrator.MigrateAsync(cancellationToken).ConfigureAwait(false);
            await RepairInterruptedAsync(cancellationToken).ConfigureAwait(false);
            _initialized = true;
        }
        finally
        {
            _initGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<int> RepairInterruptedAsync(CancellationToken cancellationToken = default)
    {
        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var now = DateTimeOffset.Now.ToUnixTimeMilliseconds();

            var items = await db.DownloadItems
                .Where(item => item.Outcome == (int)DownloadOutcome.Running)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var item in items)
            {
                item.Outcome = (int)DownloadOutcome.Interrupted;
                item.CompletedAtUtc = now;
                item.LastUpdatedUtc = now;
                item.FailureCode ??= "interrupted";
                item.FailureMessage ??= "上次运行未正常结束。";
            }

            var attempts = await db.DownloadAttempts
                .Where(attempt => attempt.Outcome == (int)DownloadOutcome.Running)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            foreach (var attempt in attempts)
            {
                attempt.Outcome = (int)DownloadOutcome.Interrupted;
                attempt.EndedAtUtc = now;
                attempt.FailureCode ??= "interrupted";
                attempt.ErrorMessage ??= "上次运行未正常结束。";
            }

            if (items.Count > 0 || attempts.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                _logger.LogInformation(
                    "启动修复：{Items} 条记录、{Attempts} 次尝试被标记为已中断。",
                    items.Count,
                    attempts.Count);
            }

            return items.Count;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Guid> BeginAttemptAsync(
        DownloadSpec spec,
        int attemptNumber,
        DateTimeOffset startedAt,
        Guid? itemId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);

        await InitializeAsync(cancellationToken).ConfigureAwait(false);

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            var item = itemId is { } existingId
                ? await db.DownloadItems.FirstOrDefaultAsync(row => row.Id == existingId, cancellationToken).ConfigureAwait(false)
                : null;

            if (item is null)
            {
                item = new DownloadItemEntity
                {
                    Id = Guid.NewGuid(),
                    CreatedAtUtc = startedAt.ToUnixTimeMilliseconds(),
                    SourceUrl = spec.CanonicalUrl,
                };

                db.DownloadItems.Add(item);
            }

            item.VideoId = spec.Reference.VideoId.Value;
            item.PageIndex = spec.PageIndex ?? 1;
            item.Title = spec.Title;
            item.PartTitle = spec.PartTitle;
            item.UploaderName = spec.UploaderName;
            item.ThumbnailUrl = spec.ThumbnailUrl;
            item.DurationSeconds = spec.ExpectedDuration is { } duration ? (long)duration.TotalSeconds : null;
            item.Container = spec.Container.ToString().ToLowerInvariant();
            item.QualityLabel = spec.Quality.Label;
            item.VideoFormatId = spec.Quality.VideoFormatId;
            item.AudioFormatId = spec.Quality.AudioFormatId;
            item.Height = spec.Quality.Height;
            item.Outcome = (int)DownloadOutcome.Running;
            item.AttemptCount = attemptNumber;
            item.StartedAtUtc ??= startedAt.ToUnixTimeMilliseconds();
            item.CompletedAtUtc = null;
            item.FailureCode = null;
            item.FailureMessage = null;
            item.LastUpdatedUtc = startedAt.ToUnixTimeMilliseconds();

            db.DownloadAttempts.Add(new DownloadAttemptEntity
            {
                Id = Guid.NewGuid(),
                DownloadItemId = item.Id,
                AttemptNumber = attemptNumber,
                StartedAtUtc = startedAt.ToUnixTimeMilliseconds(),
                Outcome = (int)DownloadOutcome.Running,
            });

            await ExecuteWithRetryAsync(
                    () => db.SaveChangesAsync(cancellationToken),
                    "begin-attempt",
                    cancellationToken)
                .ConfigureAwait(false);

            return item.Id;
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or SqliteException)
        {
            _logger.LogWarning(ex, "写历史（开始尝试）失败，忽略：{Title}", spec.Title);
            return itemId ?? Guid.Empty;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task CompleteAttemptAsync(
        Guid itemId,
        int attemptNumber,
        DownloadOutcome outcome,
        string? filePath,
        long? fileSizeBytes,
        AppError? failure,
        DateTimeOffset finishedAt,
        CancellationToken cancellationToken = default)
    {
        if (itemId == Guid.Empty)
        {
            return;
        }

        await InitializeAsync(cancellationToken).ConfigureAwait(false);

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            var item = await db.DownloadItems.FirstOrDefaultAsync(row => row.Id == itemId, cancellationToken).ConfigureAwait(false);
            if (item is null)
            {
                return;
            }

            item.Outcome = (int)outcome;
            item.LastUpdatedUtc = finishedAt.ToUnixTimeMilliseconds();

            if (outcome == DownloadOutcome.Completed)
            {
                item.FilePath = filePath;
                item.FileSizeBytes = fileSizeBytes;
                item.FailureCode = null;
                item.FailureMessage = null;
            }
            else
            {
                item.FailureCode = failure?.Code;
                item.FailureMessage = failure?.UserMessage;
            }

            if (outcome != DownloadOutcome.Running)
            {
                item.CompletedAtUtc = finishedAt.ToUnixTimeMilliseconds();
            }

            var attempt = await db.DownloadAttempts
                .FirstOrDefaultAsync(
                    row => row.DownloadItemId == itemId && row.AttemptNumber == attemptNumber,
                    cancellationToken)
                .ConfigureAwait(false);

            if (attempt is not null)
            {
                attempt.Outcome = (int)outcome;
                attempt.EndedAtUtc = finishedAt.ToUnixTimeMilliseconds();
                attempt.FailureCode = failure?.Code;
                attempt.ErrorMessage = failure?.UserMessage;
                attempt.BytesDownloaded = fileSizeBytes;
            }

            await ExecuteWithRetryAsync(
                    () => db.SaveChangesAsync(cancellationToken),
                    "complete-attempt",
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or SqliteException)
        {
            _logger.LogWarning(ex, "写历史（结束尝试）失败，忽略：{ItemId}", itemId);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<PagedResult<DownloadHistoryEntry>> QueryAsync(
        HistoryQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await InitializeAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var rows = db.DownloadItems.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            var keyword = query.SearchText.Trim();
            var escaped = keyword
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
            var pattern = $"%{escaped}%";

            rows = rows.Where(row =>
                EF.Functions.Like(row.Title, pattern, "\\")
                || (row.UploaderName != null && EF.Functions.Like(row.UploaderName, pattern, "\\"))
                || (row.FilePath != null && EF.Functions.Like(row.FilePath, pattern, "\\"))
                || EF.Functions.Like(row.VideoId, pattern, "\\"));
        }

        if (query.Outcome is { } outcome)
        {
            rows = rows.Where(row => row.Outcome == (int)outcome);
        }

        var total = await rows.CountAsync(cancellationToken).ConfigureAwait(false);

        var entities = await rows
            .OrderByDescending(row => row.CreatedAtUtc)
            .ThenByDescending(row => row.LastUpdatedUtc)
            .Skip((query.SafePage - 1) * query.SafePageSize)
            .Take(query.SafePageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var items = entities.Select(Map).ToList();

        return new PagedResult<DownloadHistoryEntry>(items, total, query.SafePage, query.SafePageSize);
    }

    /// <inheritdoc />
    public async Task<DownloadHistoryEntry?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var row = await db.DownloadItems.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken).ConfigureAwait(false);

        return row is null ? null : Map(row);
    }

    /// <inheritdoc />
    public async Task<HistorySummary> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

        var groups = await db.DownloadItems
            .AsNoTracking()
            .GroupBy(item => item.Outcome)
            .Select(group => new { Outcome = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var bytes = await db.DownloadItems
            .AsNoTracking()
            .Where(item => item.Outcome == (int)DownloadOutcome.Completed && item.FileSizeBytes != null)
            .SumAsync(item => item.FileSizeBytes ?? 0, cancellationToken)
            .ConfigureAwait(false);

        int CountOf(DownloadOutcome outcome)
            => groups.FirstOrDefault(group => group.Outcome == (int)outcome)?.Count ?? 0;

        return new HistorySummary(
            groups.Sum(group => group.Count),
            CountOf(DownloadOutcome.Completed),
            CountOf(DownloadOutcome.Failed),
            CountOf(DownloadOutcome.Canceled),
            CountOf(DownloadOutcome.Interrupted),
            bytes);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteAsync(Guid id, bool deleteFile, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken).ConfigureAwait(false);

        string? fileToDelete = null;

        if (deleteFile)
        {
            var entry = await GetAsync(id, cancellationToken).ConfigureAwait(false);
            fileToDelete = entry?.FilePath is { Length: > 0 } path ? path : null;
        }

        await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await using var db = await _factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);

            var item = await db.DownloadItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);
            if (item is null)
            {
                return false;
            }

            db.DownloadItems.Remove(item);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }

        if (fileToDelete is not null)
        {
            try
            {
                if (File.Exists(fileToDelete))
                {
                    File.Delete(fileToDelete);
                    _logger.LogInformation("已删除文件：{Path}", fileToDelete);
                }
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "删除文件失败（记录已删除）：{Path}", fileToDelete);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogWarning(ex, "删除文件被拒绝（记录已删除）：{Path}", fileToDelete);
            }
        }

        return true;
    }

    /// <summary>
    /// 执行一次写操作；遇到 SQLITE_BUSY/LOCKED（5/6）按 50/100/200ms 退避重试。
    /// 正常情况有写入信号量串行化，这里只兜底外部进程占用（例如用户拿 DB 浏览器打开了库）。
    /// </summary>
    private async Task<T> ExecuteWithRetryAsync<T>(
        Func<Task<T>> action,
        string operation,
        CancellationToken cancellationToken)
    {
        const int maxAttempts = 4;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action().ConfigureAwait(false);
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 && attempt < maxAttempts)
            {
                var delay = TimeSpan.FromMilliseconds(50 * Math.Pow(2, attempt - 1));
                _logger.LogWarning(
                    "数据库忙（{Operation}，第 {Attempt} 次），{Delay} 后重试。",
                    operation,
                    attempt,
                    delay);

                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static DownloadHistoryEntry Map(DownloadItemEntity row) => new(
        row.Id,
        row.VideoId,
        row.PageIndex,
        row.Title,
        row.PartTitle,
        row.UploaderName,
        row.ThumbnailUrl,
        row.DurationSeconds,
        row.Container,
        row.QualityLabel,
        row.FilePath,
        row.FileSizeBytes,
        (DownloadOutcome)row.Outcome,
        row.FailureCode,
        row.FailureMessage,
        row.AttemptCount,
        row.SourceUrl,
        DateTimeOffset.FromUnixTimeMilliseconds(row.CreatedAtUtc),
        row.StartedAtUtc is { } startedAt ? DateTimeOffset.FromUnixTimeMilliseconds(startedAt) : null,
        row.CompletedAtUtc is { } completedAt ? DateTimeOffset.FromUnixTimeMilliseconds(completedAt) : null);
}
