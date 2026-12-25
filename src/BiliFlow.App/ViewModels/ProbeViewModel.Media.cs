using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BiliFlow.App.ViewModels;

public partial class ProbeViewModel
{
    [ObservableProperty]
    public partial bool SaveSubtitles { get; set; }

    [ObservableProperty]
    public partial bool SaveCover { get; set; }

    [ObservableProperty]
    public partial bool SaveDanmaku { get; set; }

    [ObservableProperty]
    public partial string? NameTemplate { get; set; }

    [ObservableProperty]
    public partial string? NamePreview { get; set; }

    public string TemplateHint { get; } = "可用字段 {title}、{uploader}、{page}、{partTitle}、{quality}。自动附加视频号和扩展名。";

    private MediaExtras Extras => new(SaveSubtitles, SaveCover, SaveDanmaku, NameTemplate?.Trim());

    partial void OnSaveSubtitlesChanged(bool value) => RefreshDownloadSpec();

    partial void OnSaveCoverChanged(bool value) => RefreshDownloadSpec();

    partial void OnSaveDanmakuChanged(bool value) => RefreshDownloadSpec();

    partial void OnNameTemplateChanged(string? value) => RefreshDownloadSpec();

    private void UpdatePreview(DownloadSpec spec)
    {
        var stem = MediaFileName.Stem(spec) ?? $"{spec.Title} [{spec.Reference.VideoId.Value}]";
        NamePreview = $"预计文件名  {stem}.{YtDlpDownloadArguments.ContainerArgument(spec.Container)}";
    }
}
