using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BiliFlow.App.ViewModels;

/// <summary>
/// 单任务下载的界面状态：目录、进度、速度、剩余时间、取消与"打开所在文件夹"。
/// 只做编排与展示；进程调用、磁盘校验、错误分类都在 Core / Infrastructure。
/// </summary>
public partial class DownloadViewModel : ObservableObject
{
    private readonly IDownloadQueue _queue;
    private readonly IOutputDirectoryValidator _validator;
    private readonly IShellLauncher _shell;
    private readonly IToolchainService _toolchain;
    private readonly ILogger<DownloadViewModel> _logger;

    private DownloadSpec? _spec;
    private TaskCompletionSource<DownloadJobSnapshot?>? _observed;

    /// <summary>创建实例。</summary>
    public DownloadViewModel(
        IDownloadQueue queue,
        IOutputDirectoryValidator validator,
        IShellLauncher shell,
        IToolchainService toolchain,
        ILogger<DownloadViewModel> logger)
    {
        _queue = queue;
        _validator = validator;
        _shell = shell;
        _toolchain = toolchain;
        _logger = logger;
    }

    /// <summary>下载目录（用户可修改）。</summary>
    [ObservableProperty]
    public partial string DirectoryPath { get; set; } = string.Empty;

    /// <summary>是否已有可下载的目标（探测成功且选了清晰度）。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool HasSpec { get; set; }

    /// <summary>是否正在下载。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsDownloading { get; set; }

    /// <summary>是否显示进度区域。</summary>
    [ObservableProperty]
    public partial bool IsProgressVisible { get; set; }

    /// <summary>进度是否无法确定（准备/合并阶段）。</summary>
    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; set; }

    /// <summary>进度百分比（0..100）。</summary>
    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    /// <summary>阶段文案。</summary>
    [ObservableProperty]
    public partial string? PhaseText { get; set; }

    /// <summary>进度摘要：百分比 · 速度 · 剩余。</summary>
    [ObservableProperty]
    public partial string? SummaryText { get; set; }

    /// <summary>已下载 / 总量。</summary>
    [ObservableProperty]
    public partial string? BytesText { get; set; }

    /// <summary>是否下载完成。</summary>
    [ObservableProperty]
    public partial bool HasCompleted { get; set; }

    /// <summary>完成提示（含保存路径）。</summary>
    [ObservableProperty]
    public partial string? ResultText { get; set; }

    /// <summary>是否失败。</summary>
    [ObservableProperty]
    public partial bool HasFailure { get; set; }

    /// <summary>失败提示。</summary>
    [ObservableProperty]
    public partial string? FailureText { get; set; }

    /// <summary>是否有需要提醒的事项（例如容器与编码的兼容性）。</summary>
    [ObservableProperty]
    public partial bool HasWarning { get; set; }

    /// <summary>提醒文案。</summary>
    [ObservableProperty]
    public partial string? WarningText { get; set; }

    /// <summary>最近一次下载得到的文件路径。</summary>
    [ObservableProperty]
    public partial string? LastFilePath { get; set; }

    /// <summary>为新的探测结果准备下载目标。</summary>
    /// <param name="spec">下载描述（目录取自设置）。</param>
    /// <param name="settings">当前设置。</param>
    public void Prepare(DownloadSpec spec, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (_spec is null || DirectoryPath == _spec.OutputDirectory)
        {
            DirectoryPath = spec.OutputDirectory;
        }

        Detach();
        _spec = spec;
        HasSpec = true;

        ClearOutcome();

        var ffmpegAvailable = _toolchain.LastKnown?.CanMerge ?? false;
        var check = FormatSelectionPolicy.Evaluate(spec.Quality, spec.Container, ffmpegAvailable);

        HasWarning = !string.IsNullOrWhiteSpace(check.Warning);
        WarningText = check.Warning;

        if (!check.CanProceed)
        {
            // 缺 FFmpeg 时不阻止展示，但要在开始下载前说清楚。
            HasWarning = true;
            WarningText = check.Error?.UserMessage ?? WarningText;
        }

        PhaseText = "等待开始";
        SummaryText = null;
        BytesText = null;
        ProgressValue = 0;
        IsProgressVisible = false;
        IsProgressIndeterminate = false;

        _logger.LogDebug(
            "准备下载：{Name} 清晰度={Quality} 目录={Directory}",
            spec.DisplayName,
            spec.Quality.Label,
            settings.DownloadDirectory ?? spec.OutputDirectory);
    }

    /// <summary>清空下载目标（例如重新探测或探测失败）。</summary>
    public void Reset()
    {
        Detach();
        _spec = null;
        HasSpec = false;
        IsProgressVisible = false;
        IsProgressIndeterminate = false;
        IsDownloading = false;
        ProgressValue = 0;
        DirectoryPath = string.Empty;
        ClearOutcome();
    }

    // 用户可继续解析其他视频，先前的任务仍由下载管理页跟踪。
    private void Detach()
    {
        _observed?.TrySetResult(null);
        _observed = null;
        IsDownloading = false;
    }

    /// <summary>开始下载。</summary>
    [RelayCommand(CanExecute = nameof(CanStartDownload), IncludeCancelCommand = true)]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_spec is not { } spec)
        {
            return;
        }

        ClearOutcome();

        var directory = DirectoryPath.Trim();

        var directoryCheck = _validator.Validate(directory, spec.ExpectedSizeBytes);
        if (!directoryCheck.IsValid)
        {
            ShowFailure(directoryCheck.Error ?? AppError.OutputNotWritable);
            return;
        }

        var selection = FormatSelectionPolicy.Evaluate(
            spec.Quality,
            spec.Container,
            _toolchain.LastKnown?.CanMerge ?? false);

        if (!selection.CanProceed)
        {
            ShowFailure(selection.Error ?? AppError.Unknown);
            return;
        }

        var effectiveSpec = spec with { OutputDirectory = directory };

        IsDownloading = true;
        IsProgressVisible = true;
        IsProgressIndeterminate = true;
        ProgressValue = 0;
        PhaseText = "准备下载…";
        SummaryText = null;
        BytesText = null;

        var completion = _observed = new TaskCompletionSource<DownloadJobSnapshot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        IProgress<DownloadJobSnapshot> updates = new Progress<DownloadJobSnapshot>(snapshot =>
        {
            if (completion.Task.IsCompleted)
            {
                return;
            }

            PhaseText = snapshot.StateText;
            if (snapshot.Progress is { } progress && snapshot.State is DownloadJobState.Running or DownloadJobState.Completed)
            {
                OnProgress(progress);
            }

            if (snapshot.IsFinished || snapshot.State == DownloadJobState.Paused)
            {
                completion.TrySetResult(snapshot);
            }
        });

        void Observe(object? sender, DownloadJobSnapshot snapshot)
        {
            // 在入队前订阅，避免漏掉同步完成的任务。每个请求使用独立的不可变描述。
            if (ReferenceEquals(snapshot.Spec, effectiveSpec))
            {
                updates.Report(snapshot);
            }
        }

        _queue.JobChanged += Observe;
        try
        {
            var admission = _queue.TryEnqueue(effectiveSpec);
            if (admission.Id is not { } id)
            {
                ShowFailure(AppError.Unknown with { UserMessage = admission.Error ?? "无法加入队列" });
                return;
            }

            using var registration = cancellationToken.Register(() => _queue.Cancel(id));
            var result = await completion.Task.ConfigureAwait(true);
            if (result is null || _observed != completion)
            {
                return;
            }

            if (result.State == DownloadJobState.Paused)
            {
                PhaseText = "已暂停，可在下载管理中继续";
                SummaryText = null;
                BytesText = null;
            }
            else if (result.State == DownloadJobState.Canceled)
            {
                PhaseText = "已取消";
                SummaryText = null;
                BytesText = null;
            }
            else if (result is { State: DownloadJobState.Completed, FilePath: { } filePath })
            {
                LastFilePath = filePath;
                HasCompleted = true;
                IsProgressIndeterminate = false;
                PhaseText = "已完成";
                ResultText = $"已保存：{filePath}";
                ProgressValue = 100;
            }
            else
            {
                ShowFailure(result.Failure ?? AppError.Unknown);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "下载出现未预期的错误。");
            ShowFailure(AppError.Unknown with { UserMessage = "下载失败：" + ex.Message });
        }
        finally
        {
            _queue.JobChanged -= Observe;
            _observed = null;
            IsDownloading = false;
            IsProgressIndeterminate = false;
        }
    }

    /// <summary>取消当前下载（由 <see cref="StartCommand"/> 生成的取消命令驱动）。</summary>
    private bool CanStartDownload() => HasSpec && !IsDownloading;

    /// <summary>打开输出目录（优先打开结果文件所在目录）。</summary>
    [RelayCommand]
    private void OpenFolder()
    {
        var directory = LastFilePath is { Length: > 0 } file
            ? Path.GetDirectoryName(file)
            : DirectoryPath.Trim();

        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        _shell.OpenDirectory(directory);
    }

    private void OnProgress(DownloadProgress progress)
    {
        if (progress.Percent is { } percent)
        {
            ProgressValue = Math.Clamp(percent, 0, 100);
            IsProgressIndeterminate = false;
        }
        else if (progress.Phase is DownloadPhase.Preparing or DownloadPhase.PostProcessing)
        {
            IsProgressIndeterminate = true;
        }

        IsProgressVisible = true;

        if (!string.IsNullOrWhiteSpace(progress.Message))
        {
            PhaseText = progress.Message;
        }
        else if (!string.IsNullOrWhiteSpace(progress.CurrentStreamLabel))
        {
            PhaseText = progress.CurrentStreamLabel;
        }
        else
        {
            PhaseText = PhaseLabel(progress.Phase);
        }

        SummaryText = DownloadTextFormatter.FormatSummary(progress);
        BytesText = DownloadTextFormatter.FormatBytePair(progress.BytesDownloaded, progress.BytesTotal);

        if (progress.Phase == DownloadPhase.Completed)
        {
            ProgressValue = 100;
            IsProgressIndeterminate = false;
        }
    }

    private void ShowFailure(AppError error)
    {
        HasFailure = true;
        FailureText = error.UserMessage;
        HasCompleted = false;
        IsProgressIndeterminate = false;
        PhaseText = "失败";

        _logger.LogWarning("下载失败：{Code} {Message}", error.Code, error.UserMessage);
    }

    private void ClearOutcome()
    {
        HasFailure = false;
        FailureText = null;
        HasCompleted = false;
        ResultText = null;
        LastFilePath = null;
    }

    private static string PhaseLabel(DownloadPhase phase) => phase switch
    {
        DownloadPhase.Preparing => "准备中…",
        DownloadPhase.DownloadingVideo => "下载视频流",
        DownloadPhase.DownloadingAudio => "下载音频流",
        DownloadPhase.PostProcessing => "合并音视频…",
        DownloadPhase.Finalizing => "整理文件…",
        DownloadPhase.Completed => "已完成",
        _ => "下载中…",
    };
}
