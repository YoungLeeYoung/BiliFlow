using BiliFlow.Core.Models;
using BiliFlow.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BiliFlow.App.ViewModels;

/// <summary>
/// 视频探测页。M0 阶段只做本地链接校验（不启动任何进程），
/// 元数据与清晰度探测在 M1 接入 IVideoMetadataProvider。
/// </summary>
public partial class ProbeViewModel : ViewModelBase
{
    /// <summary>用户输入的链接或视频号。</summary>
    [ObservableProperty]
    public partial string InputText { get; set; } = string.Empty;

    /// <summary>校验失败时的提示。</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    /// <summary>是否展示错误。</summary>
    [ObservableProperty]
    public partial bool HasError { get; set; }

    /// <summary>是否成功识别出视频引用。</summary>
    [ObservableProperty]
    public partial bool HasResult { get; set; }

    /// <summary>规范化后的视频地址。</summary>
    [ObservableProperty]
    public partial string? NormalizedUrl { get; set; }

    /// <summary>视频号文本。</summary>
    [ObservableProperty]
    public partial string? VideoIdText { get; set; }

    /// <summary>视频号类型（BV 号 / av 号）。</summary>
    [ObservableProperty]
    public partial string? VideoIdKindText { get; set; }

    /// <summary>分 P 描述。</summary>
    [ObservableProperty]
    public partial string? PageText { get; set; }

    /// <summary>本地校验当前输入。</summary>
    [RelayCommand]
    private void Analyze()
    {
        var result = BilibiliUrlParser.TryParse(InputText);

        if (!result.Succeeded || result.Reference is null)
        {
            HasResult = false;
            HasError = true;
            ErrorMessage = result.Error;
            return;
        }

        var reference = result.Reference;
        HasError = false;
        ErrorMessage = null;
        NormalizedUrl = reference.CanonicalUrl;
        VideoIdText = reference.VideoId.Value;
        VideoIdKindText = reference.VideoId.Kind == BiliIdKind.Bv ? "BV 号" : "av 号";
        PageText = reference.Page is int page ? $"第 {page} P" : "默认（P1）";
        HasResult = true;
    }
}
