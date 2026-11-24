using BiliFlow.App.ViewModels;
using BiliFlow.Core.Models;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.App;

/// <summary>下载历史页：载入、搜索、筛选、打开文件夹、删除（含二次确认）与重新下载。</summary>
public sealed class HistoryViewModelTests
{
    [Fact]
    public async Task Loads_First_Page_On_Creation_With_Summary()
    {
        var repository = new FakeHistoryRepository();
        repository.Entries.Add(Entry("任务甲"));
        repository.Entries.Add(Entry("任务乙", DownloadOutcome.Failed, size: null));

        var viewModel = Create(repository);
        await WaitAsync(() => viewModel.Items.Count == 2);

        viewModel.HasItems.ShouldBeTrue();
        viewModel.Items.Count.ShouldBe(2);
        viewModel.SummaryText.ShouldContain("共 2 条");
        viewModel.SummaryText.ShouldContain("已完成 1");
        viewModel.SummaryText.ShouldContain("失败 1");
    }

    [Fact]
    public async Task Search_Refreshes_With_Keyword()
    {
        var repository = new FakeHistoryRepository();
        repository.Entries.Add(Entry("初音未来"));
        repository.Entries.Add(Entry("别的视频"));

        var viewModel = Create(repository);
        await WaitAsync(() => viewModel.Items.Count == 2);

        viewModel.SearchText = "初音";
        await viewModel.SearchCommand.ExecuteAsync(null);

        viewModel.Items.Count.ShouldBe(1);
        viewModel.Items[0].DisplayName.ShouldBe("初音未来");
    }

    [Fact]
    public async Task Filter_Change_Reloads()
    {
        var repository = new FakeHistoryRepository();
        repository.Entries.Add(Entry("成功"));
        repository.Entries.Add(Entry("失败", DownloadOutcome.Failed, size: null));

        var viewModel = Create(repository);
        await WaitAsync(() => viewModel.Items.Count == 2);

        viewModel.SelectedFilter = HistoryViewModel.Filters.First(filter => filter.Label == "失败");
        await WaitAsync(() => viewModel.Items.Count == 1);

        viewModel.Items[0].DisplayName.ShouldBe("失败");
    }

    [Fact]
    public async Task OpenFolder_Uses_Shell_And_Reports_Missing_Path()
    {
        var repository = new FakeHistoryRepository();
        var filePath = Path.Combine(Path.GetTempPath(), "biliflow-history-vm", "a.mp4");
        repository.Entries.Add(Entry("有路径", size: 100, filePath: filePath));
        repository.Entries.Add(Entry("无路径", DownloadOutcome.Failed, size: null, filePath: null));

        var shell = new FakeShellLauncher();
        var viewModel = Create(repository, shell: shell);
        await WaitAsync(() => viewModel.Items.Count == 2);

        var withPath = viewModel.Items.Single(row => row.DisplayName == "有路径");
        var withoutPath = viewModel.Items.Single(row => row.DisplayName == "无路径");

        withPath.OpenFolderCommand.Execute(null);
        shell.OpenedDirectories.Single().ShouldBe(Path.GetDirectoryName(filePath));

        withoutPath.OpenFolderCommand.Execute(null);
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("没有文件路径");
        shell.OpenedDirectories.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Delete_Keeps_File_And_Removes_Row()
    {
        var repository = new FakeHistoryRepository();
        repository.Entries.Add(Entry("待删"));

        var viewModel = Create(repository);
        await WaitAsync(() => viewModel.Items.Count == 1);

        var id = repository.Entries.Single().Id;
        viewModel.Items[0].DeleteCommand.Execute(null);
        await WaitAsync(() => viewModel.Items.Count == 0);

        repository.Deletions.ShouldBe([(id, false)]);
        viewModel.HasItems.ShouldBeFalse();
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("文件保留");
        // 删除后统计必须跟着更新（真实冒烟测试里发现过统计不刷新的问题）。
        viewModel.SummaryText.ShouldContain("共 0 条");
    }

    [Fact]
    public async Task Delete_With_File_Requires_Confirmation()
    {
        var repository = new FakeHistoryRepository();
        repository.Entries.Add(Entry("要确认"));

        var viewModel = Create(repository);
        await WaitAsync(() => viewModel.Items.Count == 1);

        var row = viewModel.Items[0];
        row.RequestDeleteWithFileCommand.Execute(null);

        row.IsPendingDelete.ShouldBeTrue();
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("确认");
        repository.Deletions.ShouldBeEmpty();

        row.CancelDeleteWithFileCommand.Execute(null);
        row.IsPendingDelete.ShouldBeFalse();
        repository.Deletions.ShouldBeEmpty();

        row.RequestDeleteWithFileCommand.Execute(null);
        await row.ConfirmDeleteWithFileCommand.ExecuteAsync(null);

        repository.Deletions.Count.ShouldBe(1);
        repository.Deletions[0].DeleteFile.ShouldBeTrue();
        viewModel.Items.ShouldBeEmpty();
    }

    [Fact]
    public async Task Redownload_Enqueues_Parsed_Spec()
    {
        var repository = new FakeHistoryRepository();
        var filePath = Path.Combine(Path.GetTempPath(), "biliflow-history-vm", "b.mkv");
        repository.Entries.Add(Entry("重下任务", size: 10, filePath: filePath, container: "mkv", pageIndex: 3));

        var queue = new FakeDownloadQueue();
        var viewModel = Create(repository, queue: queue);
        await WaitAsync(() => viewModel.Items.Count == 1);

        viewModel.Items[0].RedownloadCommand.Execute(null);

        queue.Enqueued.Count.ShouldBe(1);
        var spec = queue.Enqueued[0];
        spec.Reference.VideoId.Value.ShouldBe("BV1xx411c7mD");
        spec.PageIndex.ShouldBe(3);
        spec.Container.ShouldBe(OutputContainer.Mkv);
        spec.OutputDirectory.ShouldBe(Path.GetDirectoryName(filePath)!);
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("已重新加入队列");
    }

    [Fact]
    public async Task Redownload_Without_Directory_Reports_Error()
    {
        var repository = new FakeHistoryRepository();
        repository.Entries.Add(Entry("没有目录", DownloadOutcome.Failed, size: null, filePath: null));

        var queue = new FakeDownloadQueue();
        var viewModel = Create(repository, queue: queue);
        await WaitAsync(() => viewModel.Items.Count == 1);

        viewModel.Items[0].RedownloadCommand.Execute(null);

        queue.Enqueued.ShouldBeEmpty();
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("没有可用的下载目录");
    }

    [Fact]
    public async Task Query_Failure_Shows_Status_Instead_Of_Throwing()
    {
        var repository = new FakeHistoryRepository { ThrowOnQuery = true };

        var viewModel = Create(repository);
        await WaitAsync(() => viewModel.HasStatus);

        viewModel.StatusText.ShouldNotBeNull().ShouldContain("载入历史失败");
        viewModel.Items.ShouldBeEmpty();
        viewModel.IsLoading.ShouldBeFalse();
    }

    private static HistoryViewModel Create(
        FakeHistoryRepository repository,
        FakeDownloadQueue? queue = null,
        FakeShellLauncher? shell = null)
        => new(
            repository,
            queue ?? new FakeDownloadQueue(),
            shell ?? new FakeShellLauncher(),
            NullLogger<HistoryViewModel>.Instance);

    private static async Task WaitAsync(Func<bool> condition)
        => await TestDownloads.WaitUntilAsync(condition, TimeSpan.FromSeconds(5));

    private static DownloadHistoryEntry Entry(
        string title,
        DownloadOutcome outcome = DownloadOutcome.Completed,
        long? size = 1024,
        string? filePath = @"D:\Videos\out.mp4",
        string container = "mp4",
        int pageIndex = 1)
    {
        BiliVideoId.TryParse("BV1xx411c7mD", out var id).ShouldBeTrue();

        return new DownloadHistoryEntry(
            Guid.NewGuid(),
            id!.Value,
            pageIndex,
            title,
            null,
            "UP主",
            null,
            212,
            container,
            "1080P",
            filePath,
            size,
            outcome,
            outcome == DownloadOutcome.Failed ? "http_403" : null,
            outcome == DownloadOutcome.Failed ? "B 站拒绝访问" : null,
            1,
            "https://www.bilibili.com/video/BV1xx411c7mD",
            DateTimeOffset.Now.AddMinutes(-5),
            DateTimeOffset.Now.AddMinutes(-5),
            DateTimeOffset.Now);
    }
}
