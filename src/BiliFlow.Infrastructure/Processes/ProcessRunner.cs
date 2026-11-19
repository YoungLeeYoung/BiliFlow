using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Processes;
using Microsoft.Extensions.Logging;

namespace BiliFlow.Infrastructure.Processes;

/// <summary>
/// 外部进程调用的唯一实现：参数逐项传递、UTF-8 解码、并发读取 stdout/stderr、
/// 超时与取消统一终止进程树。UI 层不接触本类型，只通过 <see cref="IProcessRunner"/> 使用。
/// </summary>
public sealed class ProcessRunner : IProcessRunner
{
    /// <summary>取消/超时后等待进程自行退出的上限，超过则放弃等待（此时进程树已被强制终止）。</summary>
    private static readonly TimeSpan KillGrace = TimeSpan.FromSeconds(3);

    private const int WindowsFileNotFound = 2;

    private readonly ILogger<ProcessRunner> _logger;

    /// <summary>创建实例。</summary>
    public ProcessRunner(ILogger<ProcessRunner> logger) => _logger = logger;

    /// <inheritdoc />
    public async Task<ProcessResult> RunAsync(
        ProcessRequest request,
        Action<string>? onStandardOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ExecutablePath);

        var startInfo = CreateStartInfo(request);
        foreach (var argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            if (!process.Start())
            {
                throw new ProcessException(
                    ProcessFailureKind.StartFailed,
                    $"无法启动进程：{request.ExecutablePath}",
                    request.ExecutablePath);
            }
        }
        catch (Win32Exception ex)
        {
            var kind = ex.NativeErrorCode == WindowsFileNotFound
                ? ProcessFailureKind.ExecutableNotFound
                : ProcessFailureKind.StartFailed;

            throw new ProcessException(kind, DescribeStartFailure(request.ExecutablePath, kind, ex), request.ExecutablePath, ex);
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linkedCts.CancelAfter(request.Timeout);

        var stdoutTask = PumpAsync(
            process.StandardOutput,
            request.MaxStandardOutputCharacters,
            onStandardOutputLine,
            linkedCts.Token);

        var stderrTask = PumpAsync(process.StandardError, request.MaxStandardErrorCharacters, onLine: null, linkedCts.Token);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            await KillTreeAsync(process).ConfigureAwait(false);

            var kind = cancellationToken.IsCancellationRequested
                ? ProcessFailureKind.Canceled
                : ProcessFailureKind.Timeout;

            var message = kind == ProcessFailureKind.Canceled
                ? "操作已取消，进程已终止。"
                : $"进程超过 {request.Timeout.TotalSeconds:0.#} 秒未结束，已强制终止。";

            throw new ProcessException(kind, message, request.ExecutablePath);
        }

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        stopwatch.Stop();

        var result = new ProcessResult(
            process.ExitCode,
            stdout.Text,
            stderr.Text,
            stdout.Truncated || stderr.Truncated,
            stopwatch.Elapsed);

        _logger.LogDebug(
            "进程结束：{Executable} 退出码={ExitCode} 耗时={DurationMs}ms 截断={Truncated}",
            Path.GetFileName(request.ExecutablePath),
            result.ExitCode,
            (long)result.Duration.TotalMilliseconds,
            result.WasOutputTruncated);

        return result;
    }

    private static ProcessStartInfo CreateStartInfo(ProcessRequest request)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = request.ExecutablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        if (!string.IsNullOrWhiteSpace(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        return startInfo;
    }

    private static string DescribeStartFailure(string executablePath, ProcessFailureKind kind, Win32Exception exception)
        => kind == ProcessFailureKind.ExecutableNotFound
            ? $"未找到可执行文件：{executablePath}"
            : $"启动进程失败：{executablePath}（{exception.Message}）";

    /// <summary>强制终止整棵进程树，并给进程一个有界的时间退出。</summary>
    private async Task KillTreeAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or Win32Exception)
        {
            _logger.LogWarning("终止进程树时出现问题：{Reason}", ex.Message);
            return;
        }

        try
        {
            using var graceCts = new CancellationTokenSource(KillGrace);
            await process.WaitForExitAsync(graceCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("进程在 {GraceSeconds} 秒内没有退出，已放弃等待。", KillGrace.TotalSeconds);
        }
    }

    /// <summary>
    /// 持续读取输出流直到结束，超过上限后继续排空但不再累积；
    /// 提供 <paramref name="onLine"/> 时按行回调（进度解析依赖这个回调，不能用"等进程结束再解析"）。
    /// </summary>
    private async Task<PumpResult> PumpAsync(
        StreamReader reader,
        int maxCharacters,
        Action<string>? onLine,
        CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        var buffer = new char[8192];
        var lineBuffer = onLine is null ? null : new StringBuilder();
        var truncated = false;

        try
        {
            while (true)
            {
                var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                if (builder.Length >= maxCharacters)
                {
                    truncated = true;
                }
                else
                {
                    var take = Math.Min(read, maxCharacters - builder.Length);
                    builder.Append(buffer, 0, take);
                    if (take < read)
                    {
                        truncated = true;
                    }
                }

                if (lineBuffer is not null)
                {
                    AppendAndEmitLines(lineBuffer, buffer.AsSpan(0, read), onLine!);
                }
            }

            // 进程结束时最后一行可能没有换行符，补发一次。
            if (lineBuffer is { Length: > 0 } && onLine is not null)
            {
                Emit(onLine, lineBuffer.ToString());
                lineBuffer.Clear();
            }
        }
        catch (OperationCanceledException)
        {
            // 进程被终止，保留已读取的内容。
        }
        catch (IOException ex)
        {
            _logger.LogDebug("读取进程输出时流被关闭：{Reason}", ex.Message);
        }

        return new PumpResult(builder.ToString(), truncated);
    }

    private static void AppendAndEmitLines(StringBuilder lineBuffer, ReadOnlySpan<char> chunk, Action<string> onLine)
    {
        while (true)
        {
            var newlineIndex = chunk.IndexOf('\n');
            if (newlineIndex < 0)
            {
                lineBuffer.Append(chunk);
                return;
            }

            lineBuffer.Append(chunk[..newlineIndex]);
            Emit(onLine, lineBuffer.ToString());
            lineBuffer.Clear();
            chunk = chunk[(newlineIndex + 1)..];
        }
    }

    /// <summary>回调在读取线程执行：这里的异常绝不能影响进程读取，因此单独兜住并只记日志。</summary>
    private static void Emit(Action<string> onLine, string line)
    {
        try
        {
            onLine(line.TrimEnd('\r'));
        }
        catch (Exception)
        {
            // 回调方（进度解析）有责任自行处理异常；此处吞掉以保证进程输出读取不中断。
        }
    }

    private readonly record struct PumpResult(string Text, bool Truncated);
}
