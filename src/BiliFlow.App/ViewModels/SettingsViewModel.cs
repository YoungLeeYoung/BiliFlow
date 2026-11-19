using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliFlow.App.ViewModels;

/// <summary>设置页：M0 只开放下载目录与并发数，其余项在 M5 补齐。</summary>
public partial class SettingsViewModel : ViewModelBase
{
    private readonly IAppSettingsService _settings;

    /// <summary>创建设置页并从当前设置初始化。</summary>
    public SettingsViewModel(IAppSettingsService settings)
    {
        _settings = settings;

        var current = settings.Current;
        DownloadDirectory = current.DownloadDirectory ?? string.Empty;
        MaxConcurrentDownloads = current.MaxConcurrentDownloads;
    }

    /// <summary>并发数可选值。</summary>
    public IReadOnlyList<int> ConcurrencyOptions { get; } = [1, 2, 3, 4, 5, 6, 7, 8];

    /// <summary>下载目录。</summary>
    [ObservableProperty]
    public partial string DownloadDirectory { get; set; } = string.Empty;

    /// <summary>并发下载数。</summary>
    [ObservableProperty]
    public partial int MaxConcurrentDownloads { get; set; } = 2;

    /// <summary>保存结果提示。</summary>
    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    /// <summary>是否展示保存提示。</summary>
    [ObservableProperty]
    public partial bool HasStatus { get; set; }

    /// <summary>持久化当前表单值。</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        var updated = _settings.Current with
        {
            DownloadDirectory = DownloadDirectory,
            MaxConcurrentDownloads = MaxConcurrentDownloads,
        };

        await _settings.SaveAsync(updated).ConfigureAwait(true);

        var saved = _settings.Current;
        DownloadDirectory = saved.DownloadDirectory ?? string.Empty;
        MaxConcurrentDownloads = saved.MaxConcurrentDownloads;
        StatusMessage = $"已保存（{DateTime.Now:HH:mm:ss}）";
        HasStatus = true;
    }
}
