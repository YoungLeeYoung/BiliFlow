using BiliFlow.App.ViewModels;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace BiliFlow.Tests.Fakes;

/// <summary>下载器替身：记录请求、按需回放进度、返回预置结果。</summary>
internal sealed class FakeVideoDownloader : IVideoDownloader
{
    private readonly Func<DownloadSpec, IProgress<DownloadProgress>?, CancellationToken, Task<DownloadResult>> _handler;

    public FakeVideoDownloader(
        Func<DownloadSpec, IProgress<DownloadProgress>?, CancellationToken, Task<DownloadResult>> handler)
        => _handler = handler;

    public List<DownloadSpec> Requests { get; } = [];

    public static FakeVideoDownloader Succeeding(string path = @"D:\Videos\out.mp4", long size = 1024)
        => new((_, _, _) => Task.FromResult(DownloadResult.Success(path, size)));

    public static FakeVideoDownloader Failing(AppError error)
        => new((_, _, _) => Task.FromResult(DownloadResult.Failed(error)));

    /// <summary>回放一串进度后成功返回。</summary>
    public static FakeVideoDownloader Reporting(
        IReadOnlyList<DownloadProgress> progresses,
        string path = @"D:\Videos\out.mp4",
        long size = 1024)
        => new((_, progress, _) =>
        {
            if (progress is not null)
            {
                foreach (var item in progresses)
                {
                    progress.Report(item);
                }
            }

            return Task.FromResult(DownloadResult.Success(path, size));
        });

    /// <summary>一直挂起直到取消（用于验证取消路径）。</summary>
    public static FakeVideoDownloader Pending()
        => new(async (_, _, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return DownloadResult.Success(@"D:\Videos\out.mp4", 1);
        });

    public Task<DownloadResult> DownloadAsync(
        DownloadSpec spec,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(spec);
        return _handler(spec, progress, cancellationToken);
    }
}

/// <summary>固定结果的目录校验替身。</summary>
internal sealed class FakeOutputDirectoryValidator : IOutputDirectoryValidator
{
    public OutputDirectoryCheck Result { get; set; } = OutputDirectoryCheck.Ok;

    public List<string> CheckedDirectories { get; } = [];

    public OutputDirectoryCheck Validate(string directory, long? requiredBytes)
    {
        CheckedDirectories.Add(directory);
        return Result;
    }
}

/// <summary>记录被打开目录的替身。</summary>
internal sealed class FakeShellLauncher : IShellLauncher
{
    public List<string> OpenedDirectories { get; } = [];

    public void OpenDirectory(string directory) => OpenedDirectories.Add(directory);
}

/// <summary>下载相关的 ViewModel 构造辅助。</summary>
internal static class TestDownloads
{
    public static DownloadViewModel CreateViewModel(
        IVideoDownloader? downloader = null,
        FakeOutputDirectoryValidator? validator = null,
        FakeShellLauncher? shell = null,
        IToolchainService? toolchain = null)
        => new(
            downloader ?? FakeVideoDownloader.Succeeding(),
            validator ?? new FakeOutputDirectoryValidator(),
            shell ?? new FakeShellLauncher(),
            toolchain ?? FakeToolchainService.Ready(),
            NullLogger<DownloadViewModel>.Instance);

    /// <summary>轮询等待条件成立（进度回调可能经由线程池派发，不能立刻断言）。</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(5));

        while (DateTime.UtcNow < deadline && !condition())
        {
            await Task.Delay(20).ConfigureAwait(false);
        }
    }
}
