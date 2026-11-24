using BiliFlow.Core.Models;
using BiliFlow.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>SQLite 历史仓储：建库、写入、检索、级联、删除文件与启动修复（全部对真实临时库断言）。</summary>
public sealed class SqliteDownloadHistoryRepositoryTests : IDisposable
{
    private readonly string _directory;
    private readonly string _databasePath;

    public SqliteDownloadHistoryRepositoryTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "biliflow-history-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _databasePath = Path.Combine(_directory, "biliflow.db");
    }

    public void Dispose()
    {
        // Microsoft.Data.Sqlite 默认连接池会持有文件句柄，删目录前必须清空。
        SqliteConnection.ClearAllPools();

        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // 清理失败不影响测试结论。
        }
    }

    [Fact]
    public async Task Initialize_Creates_Database_And_Is_Idempotent()
    {
        await using var context = CreateContext();

        File.Exists(_databasePath).ShouldBeTrue();
        context.Repository.ShouldNotBeNull();

        await context.Repository.InitializeAsync();
        await context.Repository.InitializeAsync();

        File.Exists(_databasePath).ShouldBeTrue();
        (await context.Repository.GetSummaryAsync()).Total.ShouldBe(0);
    }

    [Fact]
    public async Task Recreates_Database_After_File_Deleted()
    {
        await using var first = CreateContext();
        var id = await first.Repository.BeginAttemptAsync(Spec("第一条"), 1, DateTimeOffset.Now);
        (await first.Repository.GetSummaryAsync()).Total.ShouldBe(1);

        await first.DisposeAsync();
        SqliteConnection.ClearAllPools();

        File.Delete(_databasePath);
        File.Exists(_databasePath).ShouldBeFalse();

        await using var second = CreateContext();
        (await second.Repository.GetSummaryAsync()).Total.ShouldBe(0);
        await second.Repository.BeginAttemptAsync(Spec("重建后"), 1, DateTimeOffset.Now);
        (await second.Repository.GetSummaryAsync()).Total.ShouldBe(1);
    }

    [Fact]
    public async Task Records_Completion_With_Path_And_Size()
    {
        await using var context = CreateContext();
        var started = DateTimeOffset.Now.AddSeconds(-30);

        var id = await context.Repository.BeginAttemptAsync(Spec("完成的任务"), 1, started);
        await context.Repository.CompleteAttemptAsync(
            id,
            1,
            DownloadOutcome.Completed,
            @"D:\Videos\out.mp4",
            75_234_071,
            null,
            DateTimeOffset.Now);

        var entry = await context.Repository.GetAsync(id);
        entry.ShouldNotBeNull();
        entry.Outcome.ShouldBe(DownloadOutcome.Completed);
        entry.FilePath.ShouldBe(@"D:\Videos\out.mp4");
        entry.FileSizeBytes.ShouldBe(75_234_071);
        entry.CompletedAt.ShouldNotBeNull();
        entry.AttemptCount.ShouldBe(1);
        entry.QualityLabel.ShouldBe("1080P · AVC");
        entry.Container.ShouldBe("mp4");
    }

    [Fact]
    public async Task Retry_Reuses_Record_And_Adds_Attempt_Row()
    {
        await using var context = CreateContext();
        var spec = Spec("会重试的任务");

        var first = await context.Repository.BeginAttemptAsync(spec, 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(first, 1, DownloadOutcome.Failed, null, null, AppError.NetworkTimeout, DateTimeOffset.Now);

        var second = await context.Repository.BeginAttemptAsync(spec, 2, DateTimeOffset.Now, first);
        await context.Repository.CompleteAttemptAsync(second, 2, DownloadOutcome.Completed, @"D:\Videos\ok.mp4", 1024, null, DateTimeOffset.Now);

        second.ShouldBe(first);
        (await context.Repository.GetSummaryAsync()).Total.ShouldBe(1);

        await using var db = context.CreateRawContext();
        var attempts = await db.DownloadAttempts.OrderBy(row => row.AttemptNumber).ToListAsync();
        attempts.Count.ShouldBe(2);
        attempts[0].Outcome.ShouldBe((int)DownloadOutcome.Failed);
        attempts[0].FailureCode.ShouldBe(AppError.NetworkTimeout.Code);
        attempts[1].Outcome.ShouldBe((int)DownloadOutcome.Completed);

        var item = await db.DownloadItems.SingleAsync();
        item.AttemptCount.ShouldBe(2);
        item.Outcome.ShouldBe((int)DownloadOutcome.Completed);
        item.FailureCode.ShouldBeNull();
    }

    [Fact]
    public async Task Query_Pages_And_Orders_Newest_First()
    {
        await using var context = CreateContext();
        var baseTime = DateTimeOffset.Now.AddHours(-5);

        for (var i = 1; i <= 7; i++)
        {
            var id = await context.Repository.BeginAttemptAsync(Spec($"任务 {i}"), 1, baseTime.AddMinutes(i));
            await context.Repository.CompleteAttemptAsync(id, 1, DownloadOutcome.Completed, $@"D:\Videos\{i}.mp4", 100 * i, null, baseTime.AddMinutes(i));
        }

        var firstPage = await context.Repository.QueryAsync(new HistoryQuery(Page: 1, PageSize: 3));
        firstPage.TotalCount.ShouldBe(7);
        firstPage.TotalPages.ShouldBe(3);
        firstPage.HasNext.ShouldBeTrue();
        firstPage.HasPrevious.ShouldBeFalse();
        firstPage.Items.Select(entry => entry.Title).ShouldBe(["任务 7", "任务 6", "任务 5"]);

        var lastPage = await context.Repository.QueryAsync(new HistoryQuery(Page: 3, PageSize: 3));
        lastPage.Items.Count.ShouldBe(1);
        lastPage.Items[0].Title.ShouldBe("任务 1");
        lastPage.HasNext.ShouldBeFalse();
        lastPage.HasPrevious.ShouldBeTrue();
    }

    [Fact]
    public async Task Query_Searches_Title_Uploader_And_Path()
    {
        await using var context = CreateContext();

        var alpha = Spec("初音未来演唱会");
        alpha = alpha with { UploaderName = "Miku" };
        var first = await context.Repository.BeginAttemptAsync(alpha, 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(first, 1, DownloadOutcome.Completed, @"D:\Videos\miku\live.mp4", 1024, null, DateTimeOffset.Now);

        var beta = Spec("普通视频");
        beta = beta with { UploaderName = "路人甲" };
        var second = await context.Repository.BeginAttemptAsync(beta, 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(second, 1, DownloadOutcome.Completed, @"D:\Videos\other.mp4", 2048, null, DateTimeOffset.Now);

        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "初音"))).Items.Count.ShouldBe(1);
        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "Miku"))).Items.Count.ShouldBe(1);
        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "miku"))).Items.Count.ShouldBe(1);
        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "other"))).Items.Count.ShouldBe(1);
        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "BV1xx411c7mD"))).Items.Count.ShouldBe(2);
        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "不存在"))).Items.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Query_Search_Does_Not_Treat_Wildcards_As_Patterns()
    {
        await using var context = CreateContext();
        var id = await context.Repository.BeginAttemptAsync(Spec("100% 纯音乐"), 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(id, 1, DownloadOutcome.Completed, @"D:\Videos\a.mp4", 1, null, DateTimeOffset.Now);

        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "%"))).Items.Count.ShouldBe(1);
        (await context.Repository.QueryAsync(new HistoryQuery(SearchText: "__"))).Items.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Query_Filters_By_Outcome_And_Summarizes()
    {
        await using var context = CreateContext();

        var ok = await context.Repository.BeginAttemptAsync(Spec("成功"), 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(ok, 1, DownloadOutcome.Completed, @"D:\Videos\a.mp4", 3000, null, DateTimeOffset.Now);

        var failed = await context.Repository.BeginAttemptAsync(Spec("失败"), 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(failed, 1, DownloadOutcome.Failed, null, null, AppError.Http403, DateTimeOffset.Now);

        var canceled = await context.Repository.BeginAttemptAsync(Spec("取消"), 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(canceled, 1, DownloadOutcome.Canceled, null, null, null, DateTimeOffset.Now);

        (await context.Repository.QueryAsync(new HistoryQuery(Outcome: DownloadOutcome.Failed))).Items.Single().Title.ShouldBe("失败");
        (await context.Repository.QueryAsync(new HistoryQuery(Outcome: DownloadOutcome.Canceled))).Items.Single().Title.ShouldBe("取消");

        var summary = await context.Repository.GetSummaryAsync();
        summary.Total.ShouldBe(3);
        summary.Completed.ShouldBe(1);
        summary.Failed.ShouldBe(1);
        summary.Canceled.ShouldBe(1);
        summary.Interrupted.ShouldBe(0);
        summary.CompletedBytes.ShouldBe(3000);

        var failedEntry = await context.Repository.GetAsync(failed);
        failedEntry!.FailureCode.ShouldBe(AppError.Http403.Code);
        failedEntry.FailureMessage.ShouldNotBeNullOrWhiteSpace();
        failedEntry.CompletedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Delete_Cascades_Attempts_And_Can_Delete_File()
    {
        await using var context = CreateContext();
        var filePath = Path.Combine(_directory, "to-delete.mp4");
        await File.WriteAllBytesAsync(filePath, [1, 2, 3]);

        var id = await context.Repository.BeginAttemptAsync(Spec("待删除"), 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(id, 1, DownloadOutcome.Completed, filePath, 3, null, DateTimeOffset.Now);

        (await context.Repository.DeleteAsync(id, deleteFile: true)).ShouldBeTrue();

        File.Exists(filePath).ShouldBeFalse();
        (await context.Repository.GetAsync(id)).ShouldBeNull();

        await using var db = context.CreateRawContext();
        (await db.DownloadAttempts.CountAsync()).ShouldBe(0);
        (await db.DownloadItems.CountAsync()).ShouldBe(0);

        (await context.Repository.DeleteAsync(Guid.NewGuid(), deleteFile: false)).ShouldBeFalse();
    }

    [Fact]
    public async Task Delete_Keeps_File_When_Not_Requested()
    {
        await using var context = CreateContext();
        var filePath = Path.Combine(_directory, "keep.mp4");
        await File.WriteAllBytesAsync(filePath, [9]);

        var id = await context.Repository.BeginAttemptAsync(Spec("保留文件"), 1, DateTimeOffset.Now);
        await context.Repository.CompleteAttemptAsync(id, 1, DownloadOutcome.Completed, filePath, 1, null, DateTimeOffset.Now);

        (await context.Repository.DeleteAsync(id, deleteFile: false)).ShouldBeTrue();

        File.Exists(filePath).ShouldBeTrue();
    }

    [Fact]
    public async Task Repair_Marks_Unfinished_Rows_As_Interrupted()
    {
        await using var context = CreateContext();

        // 模拟"上次被强杀"：记录与尝试都停在 Running。
        var id = await context.Repository.BeginAttemptAsync(Spec("被杀的任务"), 1, DateTimeOffset.Now.AddHours(-1));
        var repaired = await context.Repository.RepairInterruptedAsync();

        repaired.ShouldBe(1);

        var entry = await context.Repository.GetAsync(id);
        entry!.Outcome.ShouldBe(DownloadOutcome.Interrupted);
        entry.CompletedAt.ShouldNotBeNull();
        entry.FailureCode.ShouldBe("interrupted");

        await using var db = context.CreateRawContext();
        var attempt = await db.DownloadAttempts.SingleAsync();
        attempt.Outcome.ShouldBe((int)DownloadOutcome.Interrupted);
        attempt.EndedAtUtc.ShouldNotBeNull();

        // 再修一次不应重复计数。
        (await context.Repository.RepairInterruptedAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Query_Ten_Thousand_Rows_Pages_Fast()
    {
        await using var context = CreateContext();
        var baseTime = DateTimeOffset.Now.AddDays(-30);

        await using (var db = context.CreateRawContext())
        {
            for (var i = 0; i < 10_000; i++)
            {
                var id = Guid.NewGuid();
                db.DownloadItems.Add(new DownloadItemEntity
                {
                    Id = id,
                    VideoId = "BV1xx411c7mD",
                    PageIndex = 1,
                    Title = $"批量任务 {i}",
                    Container = "mp4",
                    QualityLabel = "1080P",
                    Outcome = (int)DownloadOutcome.Completed,
                    AttemptCount = 1,
                    SourceUrl = "https://www.bilibili.com/video/BV1xx411c7mD",
                    CreatedAtUtc = baseTime.AddSeconds(i).ToUnixTimeMilliseconds(),
                    StartedAtUtc = baseTime.AddSeconds(i).ToUnixTimeMilliseconds(),
                    CompletedAtUtc = baseTime.AddSeconds(i).ToUnixTimeMilliseconds(),
                    LastUpdatedUtc = baseTime.AddSeconds(i).ToUnixTimeMilliseconds(),
                    FileSizeBytes = 1024,
                });
            }

            await db.SaveChangesAsync();
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var page = await context.Repository.QueryAsync(new HistoryQuery(Page: 50, PageSize: 50));
        stopwatch.Stop();

        page.TotalCount.ShouldBe(10_000);
        page.Items.Count.ShouldBe(50);
        page.Items[0].Title.ShouldBe("批量任务 7549");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromMilliseconds(200));

        var searchWatch = System.Diagnostics.Stopwatch.StartNew();
        var searched = await context.Repository.QueryAsync(new HistoryQuery(SearchText: "批量任务 99"));
        searchWatch.Stop();

        searched.TotalCount.ShouldBeGreaterThan(0);
        searchWatch.Elapsed.ShouldBeLessThan(TimeSpan.FromMilliseconds(200));
    }

    private static DownloadSpec Spec(string title, string videoId = "BV1xx411c7mD")
    {
        BiliVideoId.TryParse(videoId, out var id).ShouldBeTrue();

        return new DownloadSpec(
            Reference: new VideoReference(id!),
            Title: title,
            PageIndex: null,
            PartTitle: null,
            Quality: new QualityOption
            {
                Label = "1080P · AVC",
                Selector = "137+30280",
                Height = 1080,
                VideoFormatId = "137",
                AudioFormatId = "30280",
                EstimatedSizeBytes = 64_500_000,
            },
            Container: OutputContainer.Mp4,
            OutputDirectory: @"D:\Videos",
            IsMultiPart: false,
            CookiesFilePath: null,
            ExpectedSizeBytes: 64_500_000,
            ExpectedDuration: TimeSpan.FromSeconds(212));
    }

    private RepositoryHost CreateContext()
    {
        var options = new DbContextOptionsBuilder<BiliFlowDbContext>()
            .UseSqlite($"Data Source={_databasePath}")
            .Options;

        var factory = new TestDbContextFactory(options);
        var migrator = new SqliteSchemaMigrator(_databasePath, NullLogger<SqliteSchemaMigrator>.Instance);
        var repository = new SqliteDownloadHistoryRepository(factory, migrator, NullLogger<SqliteDownloadHistoryRepository>.Instance);
        repository.InitializeAsync().GetAwaiter().GetResult();

        return new RepositoryHost(repository, factory);
    }

    /// <summary>测试用的上下文宿主，负责释放仓储与工厂。</summary>
    private sealed class RepositoryHost : IAsyncDisposable
    {
        private readonly IDbContextFactory<BiliFlowDbContext> _factory;

        public RepositoryHost(SqliteDownloadHistoryRepository repository, IDbContextFactory<BiliFlowDbContext> factory)
        {
            Repository = repository;
            _factory = factory;
        }

        public SqliteDownloadHistoryRepository Repository { get; }

        public BiliFlowDbContext CreateRawContext() => _factory.CreateDbContext();

        public ValueTask DisposeAsync()
        {
            Repository.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>最小工厂实现：每次新建上下文。</summary>
    private sealed class TestDbContextFactory : IDbContextFactory<BiliFlowDbContext>
    {
        private readonly DbContextOptions<BiliFlowDbContext> _options;

        public TestDbContextFactory(DbContextOptions<BiliFlowDbContext> options) => _options = options;

        public BiliFlowDbContext CreateDbContext() => new(_options);
    }
}
