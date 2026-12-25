using BiliFlow.Core.Models;

namespace BiliFlow.Core.Services;

/// <summary>一次"是否允许下载"的判定结果。</summary>
/// <param name="CanProceed">是否允许开始下载。</param>
/// <param name="RequiresFfmpeg">本次下载是否需要 FFmpeg。</param>
/// <param name="Warning">可以下载，但需要提醒用户的事项。</param>
/// <param name="Error">不允许下载时的原因。</param>
public sealed record FormatSelectionCheck(bool CanProceed, bool RequiresFfmpeg, string? Warning, AppError? Error);

/// <summary>
/// 下载前的档位校验：是否需要 FFmpeg、容器与编码是否匹配、缺工具时给出可行动的提示。
/// 注意：这里只做"已知信息"的判定，不猜测 B 站会员等级——可用性完全由探测结果决定。
/// </summary>
public static class FormatSelectionPolicy
{
    /// <summary>评估所选档位能否用指定容器下载。</summary>
    /// <param name="quality">用户选中的档位。</param>
    /// <param name="container">输出容器。</param>
    /// <param name="ffmpegAvailable">FFmpeg 是否可用。</param>
    public static FormatSelectionCheck Evaluate(QualityOption quality, OutputContainer container, bool ffmpegAvailable)
    {
        ArgumentNullException.ThrowIfNull(quality);

        if (container is OutputContainer.Mp3 or OutputContainer.M4a)
        {
            return ffmpegAvailable
                ? new FormatSelectionCheck(true, true, "仅保存音频，需要 FFmpeg 和 ffprobe。", null)
                : new FormatSelectionCheck(false, true, null, AppError.ToolMissingFfmpeg);
        }

        if (quality.RequiresMerge && !ffmpegAvailable)
        {
            return new FormatSelectionCheck(false, true, null, AppError.ToolMissingFfmpeg);
        }

        if (quality.IsAudioOnly)
        {
            return new FormatSelectionCheck(true, false, "该档位只有音频，下载结果为纯音频文件。", null);
        }

        return new FormatSelectionCheck(
            true,
            quality.RequiresMerge,
            ContainerCompatibilityWarning(quality.Codec, container),
            null);
    }

    /// <summary>容器与编码的兼容性提醒；兼容时返回空。</summary>
    public static string? ContainerCompatibilityWarning(string? codec, OutputContainer container)
    {
        if (container != OutputContainer.Mp4 || string.IsNullOrWhiteSpace(codec))
        {
            return null;
        }

        return codec switch
        {
            "AV1" => "AV1 编码封装进 MP4 后，部分播放器无法播放，建议改选 MKV。",
            "VP9" => "VP9 编码封装进 MP4 的兼容性有限，建议改选 MKV。",
            "HEVC" => "HEVC 编码封装进 MP4 需要系统安装 HEVC 解码器，必要时可改选 MKV。",
            _ => null,
        };
    }

    /// <summary>按编码推荐容器：AV1 / VP9 / HEVC 推荐 mkv，其余推荐 mp4。</summary>
    public static OutputContainer RecommendContainer(string? codec)
        => codec is "AV1" or "VP9" or "HEVC" ? OutputContainer.Mkv : OutputContainer.Mp4;
}
