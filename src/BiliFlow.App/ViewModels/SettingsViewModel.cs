using System.Text.Json;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliFlow.App.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly IAppSettingsService _settings;
    private readonly IToolchainService? _tools;
    private readonly IUpdateService? _updates;
    private readonly IToolRepair? _repair;

    public SettingsViewModel(IAppSettingsService settings, IToolchainService? tools = null, IToolRepair? repair = null, IUpdateService? updates = null)
    {
        _settings = settings;
        _tools = tools;
        _repair = repair;
        _updates = updates;
        var current = settings.Current;
        LoadPreferences(current);
        YtDlpPath = current.YtDlpPath;
        FfmpegPath = current.FfmpegPath;
        CookiesFilePath = current.CookiesFilePath;
        CookiesEnabled = current.CookiesEnabled;
    }

    public IReadOnlyList<int> ConcurrencyOptions { get; } = [1, 2, 3, 4, 5, 6, 7, 8];
    public IReadOnlyList<string> Themes { get; } = ["跟随系统", "浅色", "深色"];
    public IReadOnlyList<string> Containers { get; } = ["MP4", "MKV", "MP3", "M4A"];
    public IReadOnlyList<string> Presets { get; } = ["最高画质", "优先 1080P", "优先 AVC", "优先 HEVC / AV1"];

    [ObservableProperty]
    public partial string DownloadDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int MaxConcurrentDownloads { get; set; }

    [ObservableProperty]
    public partial int Theme { get; set; }

    [ObservableProperty]
    public partial int Container { get; set; }

    [ObservableProperty]
    public partial int Preset { get; set; }

    [ObservableProperty]
    public partial bool KeepPartialFiles { get; set; }

    [ObservableProperty]
    public partial int RateLimitMiB { get; set; }

    [ObservableProperty]
    public partial bool CookiesEnabled { get; set; }

    [ObservableProperty]
    public partial string? CookiesFilePath { get; set; }

    [ObservableProperty]
    public partial string? YtDlpPath { get; set; }

    [ObservableProperty]
    public partial string? FfmpegPath { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial bool HasStatus { get; set; }

    [ObservableProperty]
    public partial string Health { get; set; } = "正在检测…";

    [ObservableProperty]
    public partial string? ToolDetails { get; set; }

    [ObservableProperty]
    public partial bool Checking { get; set; }

    private void LoadPreferences(AppSettings value)
    {
        DownloadDirectory = value.DownloadDirectory ?? string.Empty;
        MaxConcurrentDownloads = value.MaxConcurrentDownloads;
        RateLimitMiB = value.RateLimitMiB;
        KeepPartialFiles = value.KeepPartialFiles;
        AutoUpdateApp = value.AutoUpdateApp;
        AutoUpdateTools = value.AutoUpdateTools;
        Theme = (int)value.Theme;
        Container = (int)value.DefaultContainer;
        Preset = (int)value.Preset;
    }

    private AppSettings Preferences => new()
    {
        DownloadDirectory = DownloadDirectory,
        MaxConcurrentDownloads = MaxConcurrentDownloads,
        RateLimitMiB = RateLimitMiB,
        KeepPartialFiles = KeepPartialFiles,
        AutoUpdateApp = AutoUpdateApp,
        AutoUpdateTools = AutoUpdateTools,
        Theme = (AppTheme)Theme,
        DefaultContainer = (OutputContainer)Container,
        Preset = (QualityPreset)Preset,
    };

    public async Task ExportAsync(Stream stream)
    {
        await JsonSerializer.SerializeAsync(stream, Preferences).ConfigureAwait(true);
        Notify("已导出偏好，不包含 Cookies 和可执行文件路径。");
    }

    public async Task ImportAsync(Stream stream)
    {
        var prefs = await JsonSerializer.DeserializeAsync<AppSettings>(stream).ConfigureAwait(true);
        if (prefs?.SchemaVersion != AppSettings.CurrentSchemaVersion || prefs.DownloadDirectory is null
            || !Enum.IsDefined(prefs.Theme) || !Enum.IsDefined(prefs.DefaultContainer) || !Enum.IsDefined(prefs.Preset))
        {
            throw new JsonException("不支持此配置文件。");
        }

        LoadPreferences(prefs.Normalized(DownloadDirectory));
        Notify("已读取偏好，请检查目录后保存。");
    }

    public void Notify(string message)
    {
        StatusMessage = message;
        HasStatus = true;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var prefs = Preferences;
        if (CookiesEnabled && (!Path.IsPathFullyQualified(CookiesFilePath ?? "") || !File.Exists(CookiesFilePath)))
        {
            Notify("请选择存在的 Cookies 文件，或关闭 Cookies。");
            return;
        }

        if (new[] { YtDlpPath, FfmpegPath }.Any(p => !string.IsNullOrWhiteSpace(p)
            && (!Path.IsPathFullyQualified(p) || !File.Exists(p) || !p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))))
        {
            Notify("组件路径应指向现有的 exe 文件，留空可自动检测。");
            return;
        }

        try
        {
            await _settings.SaveAsync(prefs with
            {
                LogLevel = _settings.Current.LogLevel,
                CookiesEnabled = CookiesEnabled,
                CookiesFilePath = CookiesFilePath,
                YtDlpPath = YtDlpPath,
                FfmpegPath = FfmpegPath,
            }).ConfigureAwait(true);
            LoadPreferences(_settings.Current);
            Notify($"已保存（{DateTime.Now:HH:mm:ss}）");
            await DetectAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Notify("保存失败：" + ex.Message);
        }
    }

    public string Edition => _updates?.Edition ?? "BiliFlow";
    public event EventHandler? UpdateLaunched;

    [ObservableProperty]
    public partial bool AutoUpdateApp { get; set; }

    [ObservableProperty]
    public partial bool AutoUpdateTools { get; set; }

    [ObservableProperty]
    public partial bool Updating { get; set; }

    [ObservableProperty]
    public partial bool UpdateReady { get; set; }

    [ObservableProperty]
    public partial string UpdateStatus { get; set; } = "可手动检查软件和下载组件。";

    public async Task InitializeAsync()
    {
        await RepairCommand.ExecuteAsync(null).ConfigureAwait(true);
        if (AutoUpdateApp || AutoUpdateTools)
        {
            await UpdateAsync(AutoUpdateApp, AutoUpdateTools, CancellationToken.None).ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private Task CheckUpdatesAsync(CancellationToken token) => UpdateAsync(true, true, token);

    private async Task UpdateAsync(bool software, bool components, CancellationToken token)
    {
        if (_updates is null || Updating || Checking)
        {
            return;
        }

        Updating = true;
        UpdateStatus = "正在检查并下载更新…";
        try
        {
            UpdateStatus = await _updates.CheckAsync(software, components, token).ConfigureAwait(true);
            UpdateReady = _updates.ReadyVersion is not null;
            if (components)
            {
                await DetectAsync().ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            UpdateStatus = "更新失败：" + ex.Message;
        }
        finally
        {
            Updating = false;
        }
    }

    [RelayCommand]
    private async Task ApplyUpdateAsync(CancellationToken token)
    {
        if (_updates is null || Updating || Checking)
        {
            return;
        }

        Updating = true;
        try
        {
            await _updates.LaunchAsync(token).ConfigureAwait(true);
            UpdateLaunched?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            UpdateStatus = ex.Message;
        }
        finally
        {
            Updating = false;
        }
    }

    private void DisplayStatus(ToolchainStatus result)
    {
        Health = result.CanProbe && result.CanMerge ? "组件正常" : "请在设置中修复";
        ToolDetails = result.YtDlp.StatusText + Environment.NewLine + result.Ffmpeg.StatusText;
    }

    [RelayCommand]
    private async Task DetectAsync()
    {
        if (_tools is null)
        {
            return;
        }

        Checking = true;
        Health = "正在检测…";
        try
        {
            var result = await _tools.DetectAsync().ConfigureAwait(true);
            DisplayStatus(result);
        }
        catch (Exception ex)
        {
            Health = "检测失败";
            ToolDetails = ex.Message;
        }
        finally
        {
            Checking = false;
        }
    }

    [RelayCommand]
    private async Task RepairAsync(CancellationToken token)
    {
        if (_repair is null || _tools is null)
        {
            return;
        }

        Checking = true;
        try
        {
            Health = "正在检测…";
            var status = await _tools.DetectAsync(token).ConfigureAwait(true);
            if (status.YtDlp.ExecutablePath is not null && status.Ffmpeg.ExecutablePath is not null
                && File.Exists(Path.Combine(Path.GetDirectoryName(status.Ffmpeg.ExecutablePath)!, "ffprobe.exe")))
            {
                DisplayStatus(status);
                return;
            }

            Health = "正在准备下载组件…";
            ToolDetails = "正在从本地或 GitHub 获取缺失组件并校验，请稍候。";
            Notify(await _repair.RestoreAsync(status, token).ConfigureAwait(true));
            await DetectAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Health = "组件准备失败，请在设置中重试";
            ToolDetails = ex.Message;
            Notify("修复失败：" + ex.Message);
        }
        finally
        {
            Checking = false;
        }
    }
}
