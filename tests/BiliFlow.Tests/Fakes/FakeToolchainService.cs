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
        => new(new ToolchainStatus(
            new ToolInfo(ExternalToolKind.YtDlp, ytDlpPath, "2026.11.18", null),
            new ToolInfo(ExternalToolKind.Ffmpeg, @"C:\tools\ffmpeg.exe", "7.0.2", null),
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
