using System.IO.Compression;
using System.Security.Cryptography;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;

namespace BiliFlow.Infrastructure.Toolchain;

/// <summary>只接收已知版本，避免从工作目录加载任意可执行文件。</summary>
public sealed class ToolRepair(IAppPaths paths) : IToolRepair
{
    internal static readonly (string Source, string Hash)[] Files =
    [
        ("yt-dlp.exe", "F5389D3698ECDE4EF06F4E6B1CE0294FE9AC1396228C8990B8D3416D6D177A7D"),
        ("ffmpeg/ffmpeg.exe", "3256173F3F8BFFD7DF12227C68ADF68025EDB1832273A9530688A7BB1ED8EDEC"),
        ("ffmpeg/ffprobe.exe", "F0D36ECBBDD3BCFAC3EFA078C96C7271C2E68B3810595552AC3B7F17E9A65C52"),
    ];

    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(15) };
    private const string YtUrl = "https://github.com/yt-dlp/yt-dlp/releases/download/2026.10.26/yt-dlp.exe";
    private const string FfUrl = "https://github.com/GyanD/codexffmpeg/releases/download/9.0.2/ffmpeg-9.0.2-essentials_build.zip";
    private const string ArchiveHash = "60F467265B1E312373DBCD92200C2618A74850F98D3D078E94296BB3FA2047BA";

    public async Task<string> RestoreAsync(ToolchainStatus status, CancellationToken cancellationToken)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "tools");
        if (!Directory.Exists(root))
        {
            root = Path.GetFullPath("../../../../../tools", AppContext.BaseDirectory);
        }

        var dir = Directory.CreateDirectory(paths.ToolsDirectory).FullName;
        var restored = 0;
        var ffPath = status.Ffmpeg.ExecutablePath;
        var archive = Path.Combine(dir, Path.GetRandomFileName());
        try
        {
            foreach (var (source, hash) in Files)
            {
                var name = Path.GetFileName(source);
                var target = Path.Combine(dir, name);
                var yt = name == "yt-dlp.exe";
                if (File.Exists(target) || (yt && status.YtDlp.ExecutablePath is not null)
                    || (!yt && ffPath is not null && !string.Equals(Path.GetDirectoryName(ffPath), dir, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var temp = Path.Combine(dir, Path.GetRandomFileName());
                try
                {
                    var local = Path.Combine(root, source);
                    if (File.Exists(local))
                    {
                        File.Copy(local, temp);
                    }
                    else if (yt)
                    {
                        await DownloadAsync(YtUrl, temp, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        if (!File.Exists(archive))
                        {
                            await DownloadAsync(FfUrl, archive, cancellationToken).ConfigureAwait(false);
                            await VerifyAsync(archive, ArchiveHash, cancellationToken).ConfigureAwait(false);
                        }

                        using var zip = ZipFile.OpenRead(archive);
                        var entry = zip.Entries.Single(item => item.Name == name);
                        await using var input = entry.Open();
                        await using var output = File.OpenWrite(temp);
                        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    }

                    await VerifyAsync(temp, hash, cancellationToken).ConfigureAwait(false);
                    File.Move(temp, target);
                    restored++;
                }
                finally
                {
                    File.Delete(temp);
                }
            }
        }
        finally
        {
            File.Delete(archive);
        }

        return $"已准备 {restored} 个组件，已有文件保持不变。";
    }

    private static async Task DownloadAsync(string url, string path, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        await using var input = await Client.GetStreamAsync(new Uri(url), timeout.Token).ConfigureAwait(false);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await input.CopyToAsync(output, timeout.Token).ConfigureAwait(false);
    }

    private static async Task VerifyAsync(string path, string hash, CancellationToken token)
    {
        await using var input = File.OpenRead(path);
        var digest = await SHA256.HashDataAsync(input, token).ConfigureAwait(false);
        if (Convert.ToHexString(digest) != hash)
        {
            throw new InvalidDataException("组件 SHA-256 校验失败，未安装。请检查下载来源后重试。");
        }
    }
}
