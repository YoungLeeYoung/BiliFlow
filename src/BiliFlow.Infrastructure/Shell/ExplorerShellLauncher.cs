using System.Diagnostics;
using BiliFlow.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Shell;

/// <summary>
/// 用资源管理器打开目录。失败只记日志、不抛异常：打开文件夹失败不应打断下载流程。
/// </summary>
public sealed class ExplorerShellLauncher : IShellLauncher
{
    private readonly ILogger<ExplorerShellLauncher> _logger;

    /// <summary>创建实例。</summary>
    public ExplorerShellLauncher(ILogger<ExplorerShellLauncher> logger) => _logger = logger;

    /// <inheritdoc />
    public void OpenDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            _logger.LogWarning("要打开的目录不存在：{Directory}", directory);
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            startInfo.ArgumentList.Add(directory);

            using var process = Process.Start(startInfo);
            _logger.LogInformation("已打开目录：{Directory}", directory);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            _logger.LogWarning(ex, "打开目录失败：{Directory}", directory);
        }
    }
}
