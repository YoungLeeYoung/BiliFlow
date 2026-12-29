using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;

namespace BiliFlow.Infrastructure.Toolchain;

public sealed partial class UpdateService(IAppPaths paths, IAppSettingsService settings,
    IToolchainService tools, IDownloadQueue queue) : IUpdateService
{
    private const string Project = "YoungLeeYoung/BiliFlow";
    private static readonly HttpClient Client = new() { DefaultRequestHeaders = { { "User-Agent", "BiliFlow-Updater" } } };
    internal HttpClient Transport { get; init; } = Client;
    internal bool Installed { get; init; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "installed.ini"));
    internal string Current { get; init; } = typeof(UpdateService).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    private (string Tag, string Path, string Hash)? _ready;

    public string Edition => $"BiliFlow {Current} · {(Installed ? "安装版" : "免安装版")}";
    public string? ReadyVersion => _ready?.Tag;

    [GeneratedRegex(@"^v?(\d+\.\d+\.\d+)(?:-(alpha|beta|rc)\.(\d+))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    internal static (Version Number, int Stage, int Revision)? Parse(string value)
    {
        var match = VersionPattern().Match(value);
        if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var number))
        {
            return null;
        }

        var stage = match.Groups[2].Value switch { "alpha" => 0, "beta" => 1, "rc" => 2, _ => 3 };
        var revision = 0;
        if (stage != 3 && !int.TryParse(match.Groups[3].Value, out revision))
        {
            return null;
        }

        return (number, stage, revision);
    }

    internal static string? SelectRelease(string current, IEnumerable<string> tags)
    {
        var baseline = Parse(current);
        return tags.Where(t => t.StartsWith('v') && baseline is { } local && Parse(t) is { } remote
                && (local.Stage != 3 || remote.Stage == 3) && remote.CompareTo(local) > 0)
            .OrderByDescending(Parse).FirstOrDefault();
    }

    private bool Busy => queue.Jobs.Any(j => j.State is DownloadJobState.Pending or DownloadJobState.Running
        or DownloadJobState.Pausing or DownloadJobState.WaitingForRetry);

    public async Task<string> CheckAsync(bool software, bool components, CancellationToken token)
    {
        var messages = new List<string>();
        async Task RunAsync(string label, Func<Task<string>> update)
        {
            try
            {
                messages.Add(label + " · " + await update().ConfigureAwait(false));
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                messages.Add(label + " · 更新失败，请重试：" + ex.Message);
            }
        }

        if (software)
        {
            _ready = null;
            await RunAsync("软件", () => PrepareAsync(token)).ConfigureAwait(false);
        }

        if (components)
        {
            await RunAsync("yt-dlp", () => UpdateToolAsync(true, token)).ConfigureAwait(false);
            await RunAsync("FFmpeg / ffprobe", () => UpdateToolAsync(false, token)).ConfigureAwait(false);
        }

        return string.Join(Environment.NewLine, messages);
    }

    private async Task<JsonDocument> ReleasesAsync(string repo, string suffix, CancellationToken token)
    {
        using var response = await Transport.GetAsync(new Uri($"https://api.github.com/repos/{repo}/releases{suffix}"), token).ConfigureAwait(false);
        if ((int)response.StatusCode is 403 or 429)
        {
            throw new HttpRequestException("GitHub 暂时限制请求，请稍后再试。");
        }

        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
    }

    private async Task<string> PrepareAsync(CancellationToken token)
    {
        using var releases = await ReleasesAsync(Project, "?per_page=100", token).ConfigureAwait(false);
        var available = releases.RootElement.EnumerateArray().Where(r => !r.GetProperty("draft").GetBoolean()
            && (Current.Contains('-') || !r.GetProperty("prerelease").GetBoolean())).ToArray();
        var tag = SelectRelease(Current, available.Select(r => r.GetProperty("tag_name").GetString()!));
        if (tag is null)
        {
            return "没有新版本";
        }

        var release = available.First(r => r.GetProperty("tag_name").GetString() == tag);
        var name = $"BiliFlow-{tag}-win-x64-" + (Installed ? "Setup.exe" : "Portable.zip");
        // Earlier releases used a lowercase setup suffix and a plain ZIP.
        if (!release.GetProperty("assets").EnumerateArray().Any(a => a.GetProperty("name").GetString() == name))
        {
            name = $"BiliFlow-{tag}-win-x64" + (Installed ? "-setup.exe" : ".zip");
        }

        var dir = Directory.CreateDirectory(Path.Combine(paths.DataDirectory, "updates")).FullName;
        var file = Path.Combine(dir, name);
        var hash = await FetchAsync(release, Project, tag, name, file, token).ConfigureAwait(false);
        _ready = (tag, file, hash);
        return $"{tag} 已下载并校验。更新会关闭当前窗口。" + (Installed ? "请按安装向导完成升级。" : "将在原目录旁解压并启动新版，旧版保留。");
    }

    private async Task<string> UpdateToolAsync(bool yt, CancellationToken token)
    {
        var status = tools.LastKnown;
        var tool = yt ? status?.YtDlp : status?.Ffmpeg;
        var custom = yt ? settings.Current.YtDlpPath : settings.Current.FfmpegPath;
        var group = yt ? ToolRepair.Files[..1] : ToolRepair.Files[1..];
        var targets = group.Select(item => Path.Combine(paths.ToolsDirectory, Path.GetFileName(item.Source))).ToArray();
        if (!string.IsNullOrWhiteSpace(custom) || tool?.Version is null
            || !string.Equals(tool.ExecutablePath, targets[0], StringComparison.OrdinalIgnoreCase))
        {
            return "跳过自定义、外部或不可用组件";
        }

        if (Busy)
        {
            return "下载队列忙，请空闲时重试";
        }

        var repo = yt ? "yt-dlp/yt-dlp" : "GyanD/codexffmpeg";
        using var doc = await ReleasesAsync(repo, "/latest", token).ConfigureAwait(false);
        var release = doc.RootElement;
        var tag = release.GetProperty("tag_name").GetString()!;
        if (!Version.TryParse(tag, out var latest) || !Version.TryParse(tool.Version.Split('-')[0], out var current))
        {
            return "无法识别版本，已跳过";
        }

        if (latest <= current)
        {
            return $"{tool.Version} 已是最新";
        }

        var receipt = targets[0] + ".sha256";
        var expected = File.Exists(receipt) ? await File.ReadAllLinesAsync(receipt, token).ConfigureAwait(false)
            : group.Select(item => item.Hash).ToArray();
        for (var i = 0; i < targets.Length; i++)
        {
            if (expected.Length != targets.Length || !await MatchesAsync(targets[i], expected[i], token).ConfigureAwait(false))
            {
                return "文件由外部管理，保持原样";
            }
        }

        var stage = Directory.CreateDirectory(Path.Combine(paths.ToolsDirectory, "update-" + Guid.NewGuid().ToString("N")));
        try
        {
            var name = yt ? "yt-dlp.exe" : $"ffmpeg-{tag}-essentials_build.zip";
            var asset = Path.Combine(stage.FullName, name);
            await FetchAsync(release, repo, tag, name, asset, token).ConfigureAwait(false);
            if (!yt)
            {
                using var zip = ZipFile.OpenRead(asset);
                foreach (var target in targets)
                {
                    var file = Path.GetFileName(target);
                    var entry = zip.Entries.Single(e => e.Name == file);
                    entry.ExtractToFile(Path.Combine(stage.FullName, file));
                }
            }

            var hashes = new List<string>();
            for (var i = 0; i < targets.Length; i++)
            {
                if (!await MatchesAsync(targets[i], expected[i], token).ConfigureAwait(false))
                {
                    return "文件由外部管理，保持原样";
                }

                hashes.Add(await HashAsync(Path.Combine(stage.FullName, Path.GetFileName(targets[i])), token).ConfigureAwait(false));
            }

            await File.WriteAllLinesAsync(Path.Combine(stage.FullName, Path.GetFileName(receipt)), hashes, token).ConfigureAwait(false);
            if (Busy)
            {
                return "下载中，已推迟更新";
            }

            ReplaceGroup(stage.FullName, [.. targets, receipt]);
            return $"已更新至 {tag}";
        }
        finally
        {
            if (!Directory.EnumerateFiles(stage.FullName, "*.bak").Any())
            {
                stage.Delete(true);
            }
        }
    }

    internal static void ReplaceGroup(string stage, string[] targets)
    {
        var committed = new Stack<(string Target, string? Backup)>();
        try
        {
            foreach (var target in targets)
            {
                var source = Path.Combine(stage, Path.GetFileName(target));
                var backup = source + ".bak";
                if (File.Exists(target))
                {
                    File.Replace(source, target, backup);
                    committed.Push((target, backup));
                }
                else
                {
                    File.Move(source, target);
                    committed.Push((target, null));
                }
            }
        }
        catch
        {
            foreach (var (target, backup) in committed)
            {
                if (backup is not null)
                {
                    File.Move(backup, target, true);
                }
                else
                {
                    File.Delete(target);
                }
            }

            throw;
        }

        foreach (var (_, backup) in committed)
        {
            if (backup is not null)
            {
                File.Delete(backup);
            }
        }
    }

    private async Task<string> FetchAsync(JsonElement release, string repo, string tag, string name, string file, CancellationToken token)
    {
        var asset = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == name);
        var digest = asset.GetProperty("digest").GetString();
        if (digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal))
        {
            throw new InvalidDataException("缺少 SHA-256，已停止更新。");
        }

        var hash = digest[7..];
        if (!await MatchesAsync(file, hash, token).ConfigureAwait(false))
        {
            var temp = file + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromMinutes(15));
                var uri = new Uri($"https://github.com/{repo}/releases/download/{tag}/{name}");
                await using (var input = await Transport.GetStreamAsync(uri, timeout.Token).ConfigureAwait(false))
                await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await input.CopyToAsync(output, timeout.Token).ConfigureAwait(false);
                }

                if (!await MatchesAsync(temp, hash, token).ConfigureAwait(false))
                {
                    throw new InvalidDataException("SHA-256 校验失败，已停止更新。");
                }

                File.Move(temp, file, true);
            }
            finally
            {
                File.Delete(temp);
            }
        }

        return hash;
    }

    internal static async Task<bool> MatchesAsync(string path, string expected, CancellationToken token)
        => File.Exists(path) && string.Equals(await HashAsync(path, token).ConfigureAwait(false), expected, StringComparison.OrdinalIgnoreCase);

    private static async Task<string> HashAsync(string path, CancellationToken token)
    {
        await using var input = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false));
    }

    public async Task LaunchAsync(CancellationToken token)
    {
        var (tag, path, hash) = _ready ?? throw new InvalidOperationException("请先检查更新。");
        if (!await MatchesAsync(path, hash, token).ConfigureAwait(false))
        {
            throw new InvalidDataException("安装包校验失败，请重新检查更新。");
        }

        if (Busy)
        {
            throw new InvalidOperationException("请等待下载完成或暂停全部任务。");
        }

        var exe = path;
        if (!Installed)
        {
            var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))?.FullName
                ?? throw new IOException("请将免安装版放在独立文件夹内。");
            var destination = Path.Combine(parent, $"BiliFlow-{tag}-win-x64");
            if (Directory.Exists(destination))
            {
                throw new IOException($"目录已存在，请检查后重试：{destination}");
            }

            var stage = Directory.CreateDirectory(Path.Combine(parent, "BiliFlow-" + Guid.NewGuid().ToString("N")));
            try
            {
                ZipFile.ExtractToDirectory(path, stage.FullName);
                var folder = Path.Combine(stage.FullName, Path.GetFileName(destination));
                if (!File.Exists(Path.Combine(folder, "BiliFlow.App.exe")))
                {
                    throw new InvalidDataException("免安装版文件不完整。");
                }

                if (Busy)
                {
                    throw new InvalidOperationException("下载队列忙，请稍后再试。");
                }

                Directory.Move(folder, destination);
                exe = Path.Combine(destination, "BiliFlow.App.exe");
            }
            finally
            {
                stage.Delete(true);
            }
        }

        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        if (!Installed)
        {
            start.ArgumentList.Add("--wait-for-update");
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("无法启动更新。");
    }
}
