using BiliFlow.Core.Models;
using BiliFlow.Infrastructure.Toolchain;
using BiliFlow.Tests.Fakes;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

public sealed class ToolRepairTests
{
    [Fact]
    public async Task RestorePreservesExistingFilesAndSupportsCleanInstall()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new TestAppPaths(root.FullName);
            var repair = new ToolRepair(paths);
            var status = new ToolchainStatus(new(ExternalToolKind.YtDlp, null, null, null),
                new(ExternalToolKind.Ffmpeg, null, null, null), DateTimeOffset.UtcNow);
            Directory.CreateDirectory(paths.ToolsDirectory);
            var names = new[] { "yt-dlp.exe", "ffmpeg.exe", "ffprobe.exe" };
            if (Environment.GetEnvironmentVariable("BILIFLOW_TEST_TOOL_DOWNLOAD") == "1")
            {
                await repair.RestoreAsync(status, CancellationToken.None);
                Directory.GetFiles(paths.ToolsDirectory).Length.ShouldBe(3);
                foreach (var name in names)
                {
                    File.Exists(Path.Combine(paths.ToolsDirectory, name)).ShouldBeTrue();
                }
            }

            foreach (var name in names)
            {
                await File.WriteAllTextAsync(Path.Combine(paths.ToolsDirectory, name), "existing");
            }

            await repair.RestoreAsync(status, CancellationToken.None);
            foreach (var name in names)
            {
                (await File.ReadAllTextAsync(Path.Combine(paths.ToolsDirectory, name))).ShouldBe("existing");
            }
        }
        finally
        {
            root.Delete(true);
        }
    }
}
