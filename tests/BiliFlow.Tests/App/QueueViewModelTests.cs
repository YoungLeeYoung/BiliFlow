using BiliFlow.App.ViewModels;
using BiliFlow.Core.Models;
using BiliFlow.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace BiliFlow.Tests.App;

/// <summary>队列页：快照驱动的列表更新、取消/重试/清理命令。</summary>
public sealed class QueueViewModelTests
{
    [Fact]
    public void Shows_Empty_Hint_Without_Jobs()
    {
        var viewModel = Create(new FakeDownloadQueue());

        viewModel.HasItems.ShouldBeFalse();
        viewModel.Items.ShouldBeEmpty();
        viewModel.SummaryText.ShouldContain("队列为空");
    }

    [Fact]
    public void Loads_Existing_Jobs_On_Creation()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec("已有任务"));

        var viewModel = Create(queue);

        viewModel.HasItems.ShouldBeTrue();
        viewModel.Items.Count.ShouldBe(1);
        viewModel.Items[0].Title.ShouldBe("已有任务");
        viewModel.Items[0].StateText.ShouldBe("等待中");
    }

    [Fact]
    public void Appends_New_Job_From_Event()
    {
        var queue = new FakeDownloadQueue();
        var viewModel = Create(queue);

        queue.Enqueue(CreateSpec("新任务"));

        viewModel.Items.Count.ShouldBe(1);
        viewModel.Items[0].CanCancel.ShouldBeTrue();
        viewModel.SummaryText.ShouldContain("共 1 个任务");
    }

    [Fact]
    public void Updates_Row_On_Progress_Without_Replacing_It()
    {
        var queue = new FakeDownloadQueue();
        var id = queue.Enqueue(CreateSpec());
        var viewModel = Create(queue);
        var row = viewModel.Items[0];

        queue.Push(queue.Jobs[0] with
        {
            State = DownloadJobState.Running,
            Attempt = 1,
            Progress = new DownloadProgress(
                DownloadPhase.DownloadingVideo,
                Percent: 37.5,
                BytesDownloaded: 1_048_576,
                BytesTotal: 4_194_304,
                BytesPerSecond: 512 * 1024),
        });

        viewModel.Items[0].ShouldBeSameAs(row);
        viewModel.Items[0].Percent.ShouldBe(37.5);
        viewModel.Items[0].StateText.ShouldBe("下载中");
        viewModel.Items[0].DetailText.ShouldContain("1.0 MB");
        viewModel.Items[0].DetailText.ShouldContain("/s");
        viewModel.Items[0].IsProgressVisible.ShouldBeTrue();
        viewModel.Items[0].IsProgressIndeterminate.ShouldBeFalse();
        viewModel.Items[0].Id.ShouldBe(id);
    }

    [Fact]
    public void Shows_Indeterminate_Progress_During_Merge()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec());
        var viewModel = Create(queue);

        queue.Push(queue.Jobs[0] with
        {
            State = DownloadJobState.Running,
            Progress = new DownloadProgress(DownloadPhase.PostProcessing, Message: "合并中"),
        });

        viewModel.Items[0].IsProgressIndeterminate.ShouldBeTrue();
        viewModel.Items[0].DetailText.ShouldBeEmpty();
    }

    [Fact]
    public void Marks_Failed_Row_As_Retryable()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec());
        var viewModel = Create(queue);

        queue.Push(queue.Jobs[0] with
        {
            State = DownloadJobState.Failed,
            Attempt = 4,
            Failure = AppError.Http429,
            FinishedAt = DateTimeOffset.Now,
        });

        viewModel.Items[0].IsFailed.ShouldBeTrue();
        viewModel.Items[0].CanRetry.ShouldBeTrue();
        viewModel.Items[0].CanCancel.ShouldBeFalse();
        viewModel.Items[0].MessageText.ShouldNotBeNullOrWhiteSpace();
        viewModel.SummaryText.ShouldContain("失败 1");
    }

    [Fact]
    public void Cancel_Command_Cancels_Through_Row()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec());
        var viewModel = Create(queue);

        viewModel.Items[0].CancelCommand.Execute(null);

        queue.Jobs[0].State.ShouldBe(DownloadJobState.Canceled);
        viewModel.Items[0].IsCanceled.ShouldBeTrue();
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("取消");
    }

    [Fact]
    public void Retry_Command_Requeues_Through_Row()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec());
        var viewModel = Create(queue);

        queue.Push(queue.Jobs[0] with { State = DownloadJobState.Failed, Failure = AppError.Http403 });
        viewModel.Items[0].RetryCommand.Execute(null);

        queue.Jobs[0].State.ShouldBe(DownloadJobState.Pending);
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("重新排队");
    }

    [Fact]
    public void CancelAll_And_ClearFinished_Work()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec("A"));
        queue.Enqueue(CreateSpec("B"));
        var viewModel = Create(queue);

        viewModel.CancelAllCommand.Execute(null);
        viewModel.StatusText.ShouldNotBeNull().ShouldContain("2");

        viewModel.ClearFinishedCommand.Execute(null);

        viewModel.Items.ShouldBeEmpty();
        viewModel.HasItems.ShouldBeFalse();
        queue.Jobs.ShouldBeEmpty();
    }

    [Fact]
    public void ClearFinished_Without_Finished_Jobs_Reports_Nothing_To_Do()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec());
        var viewModel = Create(queue);

        viewModel.ClearFinishedCommand.Execute(null);

        viewModel.StatusText.ShouldBe("没有可清理的任务。");
        viewModel.Items.Count.ShouldBe(1);
    }

    private static QueueViewModel Create(FakeDownloadQueue queue)
        => new(queue, NullLogger<QueueViewModel>.Instance);

    [Fact]
    public void PauseAndResumeActionsKeepTheSameRow()
    {
        var queue = new FakeDownloadQueue();
        queue.Enqueue(CreateSpec());
        var vm = new QueueViewModel(queue, NullLogger<QueueViewModel>.Instance);
        var row = vm.Items.Single();
        row.TogglePauseCommand.Execute(null);
        vm.PausedCount.ShouldBe(1);
        row.PauseLabel.ShouldBe("继续");
        vm.ResumeAllCommand.Execute(null);
        row.IsPaused.ShouldBeFalse();
        vm.PauseAllCommand.Execute(null);
        row.IsPaused.ShouldBeTrue();
        row.TogglePauseCommand.Execute(null);
        vm.PausedCount.ShouldBe(0);
        vm.Items.Single().ShouldBeSameAs(row);
    }

    private static DownloadSpec CreateSpec(string title = "示例标题")
    {
        BiliVideoId.TryParse("BV1xx411c7mD", out var id).ShouldBeTrue();

        return new DownloadSpec(
            Reference: new VideoReference(id!),
            Title: title,
            PageIndex: null,
            PartTitle: null,
            Quality: new QualityOption { Label = "1080P · AVC · 需合并", Selector = "137+30280", Height = 1080 },
            Container: OutputContainer.Mp4,
            OutputDirectory: @"D:\Videos");
    }
}
