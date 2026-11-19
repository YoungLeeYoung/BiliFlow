using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;

namespace BiliFlow.Tests.Fakes;

/// <summary>固定工具链状态的替身（探测测试不需要真实进程）。</summary>
internal sealed class FakeToolchainService : IToolchainService
{
    private readonly ToolchainStatus _status;

    private FakeToolchainService(ToolchainStatus status) => _status = status;

    public ToolchainStatus? LastKnown => _status;

    public int DetectCalls { get; private set; }

    public static FakeToolchainService Ready(string ytDlpPath = @"C:\tools\yt-dlp.exe")
        => Ready(ytDlpPath, @"C:\tools\ffmpeg.exe");

    /// <summary>yt-dlp 与 FFmpeg 都可用，且指向真实的临时路径（联机测试用）。</summary>
    public static FakeToolchainService Ready(string ytDlpPath, string ffmpegPath)
        => new(new ToolchainStatus(
            new ToolInfo(ExternalToolKind.YtDlp, ytDlpPath, "2026.11.18", null),
            new ToolInfo(ExternalToolKind.Ffmpeg, ffmpegPath, "7.0.2", null),
            DateTimeOffset.Now));

    /// <summary>只有 yt-dlp 可用：需要合并的档位必须被拦下。</summary>
    public static FakeToolchainService MissingFfmpeg(string ytDlpPath = @"C:\tools\yt-dlp.exe")
        => new(new ToolchainStatus(
            new ToolInfo(ExternalToolKind.YtDlp, ytDlpPath, "2026.11.18", null),
            new ToolInfo(ExternalToolKind.Ffmpeg, null, null, "未找到 FFmpeg。"),
            DateTimeOffset.Now));

    public static FakeToolchainService MissingYtDlp()
        => new(new ToolchainStatus(
            new ToolInfo(ExternalToolKind.YtDlp, null, null, "未找到 yt-dlp。"),
            new ToolInfo(ExternalToolKind.Ffmpeg, null, null, "未找到 FFmpeg。"),
            DateTimeOffset.Now));

    public Task<ToolchainStatus> DetectAsync(CancellationToken cancellationToken = default)
    {
        DetectCalls++;
        return Task.FromResult(_status);
    }
}
