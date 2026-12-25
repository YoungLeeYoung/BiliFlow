namespace BiliFlow.Core.Models;

/// <summary>输出容器格式。</summary>
public enum OutputContainer
{
    /// <summary>MP4：兼容性最好，适合在手机/电视/播放器上直接播放。</summary>
    Mp4,

    /// <summary>MKV：封装能力强，适合 AV1/HEVC + Opus/FLAC 等 MP4 不支持的组合。</summary>
    Mkv,

    Mp3,
    M4a,
}
