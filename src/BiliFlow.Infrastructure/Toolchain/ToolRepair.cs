using System.Security.Cryptography;
using BiliFlow.Core.Abstractions;

namespace BiliFlow.Infrastructure.Toolchain;

/// <summary>只接收已知版本，避免从工作目录加载任意可执行文件。</summary>
public sealed class ToolRepair(IAppPaths paths) : IToolRepair
{
    private static readonly (string Source, string Hash)[] Files =
    [
        ("yt-dlp.exe", "F5389D3698ECDE4EF06F4E6B1CE0294FE9AC1396228C8990B8D3416D6D177A7D"),
        ("ffmpeg/ffmpeg.exe", "3256173F3F8BFFD7DF12227C68ADF68025EDB1832273A9530688A7BB1ED8EDEC"),
        ("ffmpeg/ffprobe.exe", "F0D36ECBBDD3BCFAC3EFA078C96C7271C2E68B3810595552AC3B7F17E9A65C52"),
    ];

    public async Task<string> RestoreAsync(CancellationToken cancellationToken)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "tools");
        if (!Directory.Exists(root))
        {
            root = Path.GetFullPath("../../../../../tools", AppContext.BaseDirectory);
        }

        Directory.CreateDirectory(paths.ToolsDirectory);
        var restored = 0;
        var missing = new List<string>();
        foreach (var (source, hash) in Files)
        {
            var name = Path.GetFileName(source);
            var target = Path.Combine(paths.ToolsDirectory, name);
            if (File.Exists(target))
            {
                continue;
            }

            var file = Path.Combine(root, source);
            if (!File.Exists(file))
            {
                missing.Add(name);
                continue;
            }

            await using var input = File.OpenRead(file);
            var digest = await SHA256.HashDataAsync(input, cancellationToken).ConfigureAwait(false);
            if (Convert.ToHexString(digest) != hash)
            {
                missing.Add(name);
                continue;
            }

            input.Position = 0;
            var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }

                File.Move(temp, target);
                restored++;
            }
            finally
            {
                File.Delete(temp);
            }
        }

        return $"已恢复 {restored} 个组件，已有文件保持不变。"
            + (missing.Count == 0 ? "" : $"未找到匹配版本，请手动指定路径：{string.Join(", ", missing)}");
    }
}
