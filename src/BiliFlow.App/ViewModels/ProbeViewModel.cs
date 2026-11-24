using System.Collections.ObjectModel;
using System.Globalization;
using BiliFlow.Core;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BiliFlow.App.ViewModels;

/// <summary>
/// 视频探测页：解析输入 → 调用 yt-dlp 读取元数据 → 展示分 P、清晰度与容器选项。
/// 这里只做编排与展示，不直接接触进程或 HTTP（由 Core 抽象承担）。
/// </summary>
public partial class ProbeViewModel : PageViewModel
{
    private readonly IVideoMetadataProvider _metadataProvider;
    private readonly ICoverImageLoader _coverLoader;
    private readonly IAppSettingsService _settings;
    private readonly IAppPaths _paths;
    private readonly IDownloadQueue _queue;
    private readonly ILogger<ProbeViewModel> _logger;

    /// <summary>容器选项：显示文本与枚举值一一对应。</summary>
    private static readonly ContainerChoice[] ContainerChoices =
    [
        new(OutputContainer.Mp4, "MP4 · 兼容性最好"),
        new(OutputContainer.Mkv, "MKV · 支持更多编码组合"),
    ];

    /// <summary>切换分 P 时抑制下拉框自身的重入。</summary>
    private bool _suppressPartSync;

    /// <summary>当前已加载的分 P（用于判断是否需要重新探测）。</summary>
    private int? _loadedPage;

    /// <summary>最近一次探测结果（用于构造下载描述）。</summary>
    private VideoMetadata? _metadata;

    /// <summary>创建实例。</summary>
    public ProbeViewModel(
        IVideoMetadataProvider metadataProvider,
        ICoverImageLoader coverLoader,
        IAppSettingsService settings,
        IAppPaths paths,
        IDownloadQueue queue,
        DownloadViewModel download,
        ILogger<ProbeViewModel> logger)
        : base("视频探测", "粘贴 B 站视频链接或 BV / av 号，读取真实可用的清晰度与编码。")
    {
        _metadataProvider = metadataProvider;
        _coverLoader = coverLoader;
        _settings = settings;
        _paths = paths;
        _queue = queue;
        _logger = logger;

        Download = download;
        Containers = ContainerChoices;
        SelectedContainer = ResolveDefaultContainer(settings.Current);

        settings.Changed += OnSettingsChanged;
    }

    /// <summary>下载区域的状态与命令。</summary>
    public DownloadViewModel Download { get; }

    /// <summary>用户输入的链接或视频号。</summary>
    [ObservableProperty]
    public partial string InputText { get; set; } = string.Empty;

    /// <summary>是否正在探测。</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>失败提示（面向用户）。</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    /// <summary>是否展示失败提示。</summary>
    [ObservableProperty]
    public partial bool HasError { get; set; }

    /// <summary>提示信息（例如容器与编码的兼容性提醒）。</summary>
    [ObservableProperty]
    public partial string? WarningMessage { get; set; }

    /// <summary>是否展示提示信息。</summary>
    [ObservableProperty]
    public partial bool HasWarning { get; set; }

    /// <summary>是否已有探测结果。</summary>
    [ObservableProperty]
    public partial bool HasResult { get; set; }

    /// <summary>视频标题。</summary>
    [ObservableProperty]
    public partial string? VideoTitle { get; set; }

    /// <summary>UP 主。</summary>
    [ObservableProperty]
    public partial string? UploaderText { get; set; }

    /// <summary>时长文本（mm:ss 或 h:mm:ss）。</summary>
    [ObservableProperty]
    public partial string? DurationText { get; set; }

    /// <summary>视频号。</summary>
    [ObservableProperty]
    public partial string? VideoIdText { get; set; }

    /// <summary>视频号类型说明。</summary>
    [ObservableProperty]
    public partial string? VideoIdKindText { get; set; }

    /// <summary>分 P 说明。</summary>
    [ObservableProperty]
    public partial string? PageText { get; set; }

    /// <summary>规范化地址。</summary>
    [ObservableProperty]
    public partial string? NormalizedUrl { get; set; }

    /// <summary>封面原始字节（由 View 转换为位图；解码失败则只显示占位）。</summary>
    [ObservableProperty]
    public partial byte[]? CoverBytes { get; set; }

    /// <summary>是否有可显示的封面。</summary>
    [ObservableProperty]
    public partial bool HasCover { get; set; }

    /// <summary>分 P 列表（单 P 视频为空）。</summary>
    public ObservableCollection<VideoPart> Parts { get; } = [];

    /// <summary>是否有分 P 列表。</summary>
    [ObservableProperty]
    public partial bool HasParts { get; set; }

    /// <summary>当前选中的分 P。</summary>
    [ObservableProperty]
    public partial VideoPart? SelectedPart { get; set; }

    /// <summary>可选清晰度（完全由 formats 推导）。</summary>
    public ObservableCollection<QualityOption> Qualities { get; } = [];

    /// <summary>是否有可选清晰度。</summary>
    [ObservableProperty]
    public partial bool HasQualities { get; set; }

    /// <summary>当前选中的清晰度。</summary>
    [ObservableProperty]
    public partial QualityOption? SelectedQuality { get; set; }

    /// <summary>可选容器格式（带说明文本）。</summary>
    public IReadOnlyList<ContainerChoice> Containers { get; }

    /// <summary>当前选中的容器格式。</summary>
    [ObservableProperty]
    public partial ContainerChoice? SelectedContainer { get; set; }

    /// <summary>解析并探测当前输入。</summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        ClearResult();

        var parsed = BilibiliUrlParser.TryParse(InputText);
        if (parsed.Failed)
        {
            ShowError(parsed.Error!);
            return;
        }

        // 短链交给 yt-dlp 跟随跳转，其他情况用规范化地址。
        var targetUrl = parsed.RequiresShortLinkResolution
            ? parsed.ShortLink!.ToString()
            : parsed.Reference!.CanonicalUrl;

        IsBusy = true;

        try
        {
            var metadata = await _metadataProvider.ProbeUrlAsync(targetUrl, cancellationToken).ConfigureAwait(true);
            ApplyMetadata(metadata);
            await LoadCoverAsync(metadata.CoverUrl, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // 用户主动取消：不算错误，保留空状态。
            _logger.LogInformation("用户取消了视频探测。");
        }
        catch (BiliFlowException ex)
        {
            _logger.LogWarning("视频探测失败：{ErrorCode}", ex.Error.Code);
            ShowError(ex.Error.UserMessage);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "视频探测出现未预期的错误。");
            ShowError("探测时发生未预期的错误：" + ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>切换分 P 时重新探测对应页面。</summary>
    partial void OnSelectedPartChanged(VideoPart? value)
    {
        if (_suppressPartSync || value is null || IsBusy || value.Page == _loadedPage)
        {
            return;
        }

        var reference = BuildCurrentReference();
        if (reference is null)
        {
            return;
        }

        InputText = reference.VideoId.CanonicalUrl(value.Page);
        if (AnalyzeCommand.CanExecute(null))
        {
            AnalyzeCommand.Execute(null);
        }
    }

    private void ApplyMetadata(VideoMetadata metadata)
    {
        _metadata = metadata;

        var container = SelectedContainer?.Value ?? OutputContainer.Mp4;
        var catalog = FormatCatalogBuilder.Build(metadata.Formats, container);

        VideoTitle = metadata.Title;
        UploaderText = string.IsNullOrWhiteSpace(metadata.UploaderName) ? "未知 UP 主" : metadata.UploaderName;
        DurationText = FormatDuration(metadata.Duration);
        VideoIdText = metadata.Reference.VideoId.Value;
        VideoIdKindText = metadata.Reference.VideoId.Kind == BiliIdKind.Bv ? "BV 号" : "av 号";
        PageText = metadata.IsMultiPart
            ? $"共 {metadata.Parts.Count} P，当前第 {metadata.Reference.Page ?? 1} P"
            : "单 P 视频";
        NormalizedUrl = metadata.Reference.CanonicalUrl;
        _loadedPage = metadata.Reference.Page;

        _suppressPartSync = true;
        try
        {
            Parts.Clear();
            foreach (var part in metadata.Parts)
            {
                Parts.Add(part);
            }

            HasParts = Parts.Count > 0;
            SelectedPart = Parts.FirstOrDefault(part => part.Page == metadata.Reference.Page) ?? Parts.FirstOrDefault();

            Qualities.Clear();
            foreach (var option in catalog.Options)
            {
                Qualities.Add(option);
            }

            HasQualities = Qualities.Count > 0;
            SelectedQuality = Qualities.FirstOrDefault();
        }
        finally
        {
            _suppressPartSync = false;
        }

        SetWarning(catalog.Warning);
        HasResult = true;

        // 这里必须直接刷新：RefreshDownloadSpec 自身在 _suppressPartSync 为真时会提前返回，
        // 早先把这次调用包进抑制区间，导致探测成功后下载描述永远为空。
        RefreshDownloadSpec();
    }

    private async Task LoadCoverAsync(Uri? coverUri, CancellationToken cancellationToken)
    {
        if (coverUri is null)
        {
            return;
        }

        var bytes = await _coverLoader.LoadAsync(coverUri, cancellationToken).ConfigureAwait(true);
        CoverBytes = bytes;
        HasCover = bytes is { Length: > 0 };
    }

    private VideoReference? BuildCurrentReference()
    {
        if (VideoIdText is null || !BiliVideoId.TryParse(VideoIdText, out var id))
        {
            return null;
        }

        return new VideoReference(id!, _loadedPage);
    }

    private void ClearResult()
    {
        HasError = false;
        ErrorMessage = null;
        HasWarning = false;
        WarningMessage = null;
        HasResult = false;
        HasCover = false;
        CoverBytes = null;

        _suppressPartSync = true;
        try
        {
            Parts.Clear();
            HasParts = false;
            SelectedPart = null;
            Qualities.Clear();
            HasQualities = false;
            SelectedQuality = null;
        }
        finally
        {
            _suppressPartSync = false;
        }

        _loadedPage = null;
        _metadata = null;
        Download.Reset();
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        HasError = true;
        HasResult = false;
    }

    private void SetWarning(string? warning)
    {
        WarningMessage = warning;
        HasWarning = !string.IsNullOrWhiteSpace(warning);
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        SelectedContainer = ResolveDefaultContainer(settings);
        RefreshDownloadSpec();
    }

    /// <summary>清晰度或容器变化时，重建下载描述（不重新探测）。</summary>
    partial void OnSelectedQualityChanged(QualityOption? value) => RefreshDownloadSpec();

    /// <summary>容器变化时，重建下载描述。</summary>
    partial void OnSelectedContainerChanged(ContainerChoice? value) => RefreshDownloadSpec();

    /// <summary>把当前探测结果 + 选择项转换成下载描述，交给下载区域。</summary>
    private void RefreshDownloadSpec()
    {
        if (_suppressPartSync || _metadata is not { } metadata || SelectedQuality is not { } quality)
        {
            return;
        }

        var settings = _settings.Current;
        var directory = string.IsNullOrWhiteSpace(settings.DownloadDirectory)
            ? _paths.DefaultDownloadDirectory
            : settings.DownloadDirectory;

        var spec = new DownloadSpec(
            Reference: metadata.Reference,
            Title: metadata.Title,
            PageIndex: metadata.Reference.Page,
            PartTitle: SelectedPart?.Title,
            Quality: quality,
            Container: SelectedContainer?.Value ?? settings.DefaultContainer,
            OutputDirectory: directory,
            IsMultiPart: metadata.IsMultiPart,
            CookiesFilePath: settings.CookiesEnabled ? settings.CookiesFilePath : null,
            ExpectedSizeBytes: quality.EstimatedSizeBytes,
            ExpectedDuration: metadata.Duration)
        {
            UploaderName = metadata.UploaderName,
            ThumbnailUrl = metadata.CoverUrl?.ToString(),
        };

        Download.Prepare(spec, settings);
    }

    /// <summary>最近一次入队操作的结果。</summary>
    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    /// <summary>是否有入队结果可显示。</summary>
    [ObservableProperty]
    public partial bool HasStatus { get; set; }

    /// <summary>把当前选择的清晰度加入下载队列。</summary>
    [RelayCommand]
    private void EnqueueCurrent()
    {
        if (Download.CurrentSpec is not { } spec)
        {
            return;
        }

        _queue.Enqueue(spec);
        SetEnqueuedStatus(1, spec.DisplayName);
    }

    /// <summary>把该视频的全部分 P 按当前清晰度加入队列。</summary>
    [RelayCommand]
    private void EnqueueAllParts()
    {
        if (_metadata is not { } metadata || Download.CurrentSpec is not { } spec || metadata.Parts.Count == 0)
        {
            return;
        }

        var queued = 0;

        foreach (var part in metadata.Parts)
        {
            _queue.Enqueue(spec with
            {
                Reference = metadata.Reference with { Page = part.Page },
                PageIndex = part.Page,
                PartTitle = part.Title,
                IsMultiPart = true,
            });

            queued++;
        }

        SetEnqueuedStatus(queued, metadata.Title);
        _logger.LogInformation("已把 {Count} 个分 P 加入队列：{Title}", queued, metadata.Title);
    }

    private void SetEnqueuedStatus(int count, string title)
    {
        StatusMessage = count == 1 ? $"已加入队列：{title}" : $"已加入队列：{count} 个分 P（{title}）";
        HasStatus = true;
    }

    private static ContainerChoice ResolveDefaultContainer(AppSettings settings)
    {
        var container = Enum.IsDefined(settings.DefaultContainer) ? settings.DefaultContainer : OutputContainer.Mp4;
        return ContainerChoices.First(choice => choice.Value == container);
    }

    /// <summary>把时长格式化为 mm:ss / h:mm:ss。</summary>
    internal static string? FormatDuration(TimeSpan? duration)
    {
        if (duration is not { } value || value < TimeSpan.Zero)
        {
            return null;
        }

        var totalHours = (int)value.TotalHours;
        return totalHours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{totalHours}:{value.Minutes:00}:{value.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{value.Minutes:00}:{value.Seconds:00}");
    }
}
