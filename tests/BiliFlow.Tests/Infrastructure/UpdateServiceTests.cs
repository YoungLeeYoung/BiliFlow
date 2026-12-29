using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using BiliFlow.Infrastructure.Toolchain;
using BiliFlow.Tests.Fakes;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("0.1.0-beta.3", "v0.1.0-beta.10")]
    [InlineData("0.1.0-rc.1", null)]
    [InlineData("0.1.0", null)]
    [InlineData("0.0.9", "v0.0.10")]
    public void SelectsHigherVersionsWithinChannel(string current, string? expected)
    {
        UpdateService.SelectRelease(current, ["v0.1.0-beta.9", "v0.1.0-beta.10", "v0.0.10", "v2.0.0/invalid"])
            .ShouldBe(expected);
        UpdateService.SelectRelease("1.2.3-rc.5", ["v1.2.3"]).ShouldBe("v1.2.3");
    }

    [Fact]
    public void FailedPairReplacementRestoresFirstExecutable()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var stage = root.CreateSubdirectory("stage").FullName;
            var ff = Path.Combine(root.FullName, "ffmpeg.exe");
            var probe = Path.Combine(root.FullName, "ffprobe.exe");
            File.WriteAllText(ff, "old");
            File.WriteAllText(probe, "old");
            File.WriteAllText(Path.Combine(stage, "ffmpeg.exe"), "new");
            Should.Throw<IOException>(() => UpdateService.ReplaceGroup(stage, [ff, probe]));
            File.ReadAllText(ff).ShouldBe("old");
            File.ReadAllText(probe).ShouldBe("old");
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ComponentUpdateRequiresMatchingDownloadAndManagedOriginal(bool valid, bool modified)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new TestAppPaths(root.FullName);
            Directory.CreateDirectory(paths.ToolsDirectory);
            var yt = Path.Combine(paths.ToolsDirectory, "yt-dlp.exe");
            await File.WriteAllBytesAsync(yt, "old"u8.ToArray());
            await File.WriteAllTextAsync(yt + ".sha256", Hash(modified ? "custom"u8 : "old"u8));
            using var client = new HttpClient(new ReleaseHandler(valid));
            var service = new UpdateService(paths, new InMemorySettingsService(), FakeToolchainService.Ready(yt),
                new FakeDownloadQueue())
            { Transport = client };
            var result = await service.CheckAsync(false, true, CancellationToken.None);
            result.ShouldContain(modified ? "外部管理" : valid ? "已更新至" : "校验失败");
            (await File.ReadAllTextAsync(yt)).ShouldBe(valid && !modified ? "new" : "old");
            Directory.GetDirectories(paths.ToolsDirectory).ShouldBeEmpty();
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AppDownloadVerifiesHashBeforeOfferingUpdate(bool valid)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var client = new HttpClient(new ReleaseHandler(valid));
            var service = new UpdateService(new TestAppPaths(root.FullName), new InMemorySettingsService(),
                FakeToolchainService.Ready(), new FakeDownloadQueue())
            { Transport = client };
            var result = await service.CheckAsync(true, false, CancellationToken.None);
            result.ShouldContain(valid ? "已下载并校验" : "校验失败");
            service.ReadyVersion.ShouldBe(valid ? "v99.0.0" : null);
            Directory.GetFiles(root.FullName, "*.part", SearchOption.AllDirectories).ShouldBeEmpty();
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task UpdatesBothFfmpegProgramsFromVerifiedArchive()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new TestAppPaths(root.FullName);
            Directory.CreateDirectory(paths.ToolsDirectory);
            var ff = Path.Combine(paths.ToolsDirectory, "ffmpeg.exe");
            var probe = Path.Combine(paths.ToolsDirectory, "ffprobe.exe");
            await File.WriteAllBytesAsync(ff, "old"u8.ToArray());
            await File.WriteAllBytesAsync(probe, "old"u8.ToArray());
            await File.WriteAllLinesAsync(ff + ".sha256", [Hash("old"u8), Hash("old"u8)]);
            using var client = new HttpClient(new FfmpegHandler());
            var service = new UpdateService(paths, new InMemorySettingsService(),
                FakeToolchainService.Ready("external", ff), new FakeDownloadQueue())
            { Transport = client };
            var result = await service.CheckAsync(false, true, CancellationToken.None);
            result.ShouldContain("已更新至 9.1.0");
            (await File.ReadAllTextAsync(ff)).ShouldBe("ffmpeg.exe");
            (await File.ReadAllTextAsync(probe)).ShouldBe("ffprobe.exe");
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed class FfmpegHandler : HttpMessageHandler
    {
        private readonly byte[] _archive = CreateZip();

        private static byte[] CreateZip()
        {
            using var output = new MemoryStream();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
            {
                foreach (var name in new[] { "ffmpeg.exe", "ffprobe.exe" })
                {
                    using var writer = new StreamWriter(zip.CreateEntry("bin/" + name).Open());
                    writer.Write(name);
                }
            }

            return output.ToArray();
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var release = new
            {
                tag_name = "9.1.0",
                assets = new[] { new { name = "ffmpeg-9.1.0-essentials_build.zip", digest = "sha256:" + Hash(_archive) } },
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.RequestUri!.Host == "api.github.com"
                    ? new StringContent(JsonSerializer.Serialize(release)) : new ByteArrayContent(_archive),
            });
        }
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private sealed class ReleaseHandler(bool valid) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            var app = uri.AbsolutePath.Contains("BiliFlow", StringComparison.Ordinal);
            var metadata = new
            {
                tag_name = app ? "v99.0.0" : "2027.01.01",
                draft = false,
                prerelease = false,
                assets = new[] { new { name = app ? "BiliFlow-v99.0.0-win-x64-Portable.zip" : "yt-dlp.exe",
                    digest = "sha256:" + Hash("new"u8) } },
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = uri.Host == "api.github.com"
                    ? new StringContent(app ? JsonSerializer.Serialize(new[] { metadata }) : JsonSerializer.Serialize(metadata))
                    : new ByteArrayContent(valid ? "new"u8.ToArray() : "bad"u8.ToArray()),
            });
        }
    }
}
