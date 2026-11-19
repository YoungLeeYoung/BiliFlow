using System.Diagnostics;
using BiliFlow.Core.Processes;
using BiliFlow.Infrastructure.Processes;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

/// <summary>
/// 真实进程测试：验证参数传递、输出捕获、超时与取消后的进程树清理。
/// 本文件允许使用 Process API 是为了"验证没有残留进程"，生产代码仍受 BannedSymbols 限制。
/// </summary>
public sealed class ProcessRunnerTests
{
    private static readonly string CommandPrompt = Path.Combine(Environment.SystemDirectory, "cmd.exe");


    private static ProcessRunner CreateRunner() => new(NullLogger<ProcessRunner>.Instance);

    [Fact]
    public async Task RunAsync_CapturesStandardOutputAndExitCode()
    {
        var result = await CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = CommandPrompt,
            Arguments = ["/c", "echo", "biliflow-ok"],
        });

        result.Succeeded.ShouldBeTrue();
        result.StandardOutput.ShouldContain("biliflow-ok");
        result.Duration.ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public async Task RunAsync_ReturnsNonZeroExitCodeWithoutThrowing()
    {
        var result = await CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = CommandPrompt,
            Arguments = ["/c", "exit", "3"],
        });

        result.Succeeded.ShouldBeFalse();
        result.ExitCode.ShouldBe(3);
    }

    [Fact]
    public async Task RunAsync_ClickThroughStdErrIsCaptured()
    {
        var result = await CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = CommandPrompt,
            Arguments = ["/c", "echo oops 1>&2"],
        });

        result.StandardError.ShouldContain("oops");
        result.SummarizeError().ShouldContain("oops");
    }

    [Fact]
    public async Task RunAsync_PassesArgumentContainingSpacesAsSingleItem()
    {
        // 用临时批处理打印 %~1 / %~2（%~ 会剥掉引号）：若参数被拆开，第一项只会是 "first"。
        var scriptPath = Path.Combine(Path.GetTempPath(), $"biliflow-args-{Guid.NewGuid():N}.cmd");
        await File.WriteAllTextAsync(scriptPath, "@echo off\r\necho [%~1]\r\necho [%~2]\r\n");

        try
        {
            var result = await CreateRunner().RunAsync(new ProcessRequest
            {
                ExecutablePath = CommandPrompt,
                Arguments = ["/c", scriptPath, "first arg with spaces", "second"],
            });

            result.Succeeded.ShouldBeTrue();
            result.StandardOutput.ShouldContain("[first arg with spaces]", customMessage: "含空格的参数必须作为单个参数传递");
            result.StandardOutput.ShouldContain("[second]");
        }
        finally
        {
            File.Delete(scriptPath);
        }
    }

    [Fact]
    public async Task RunAsync_TruncatesHugeOutputButStillCompletes()
    {
        var result = await CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = CommandPrompt,
            Arguments = ["/c", "echo", new string('x', 4096)],
            MaxStandardOutputCharacters = 64,
        });

        result.Succeeded.ShouldBeTrue();
        result.WasOutputTruncated.ShouldBeTrue();
        result.StandardOutput.Length.ShouldBe(64);
    }

    [Fact]
    public async Task RunAsync_MissingExecutable_ThrowsExecutableNotFound()
    {
        var exception = await Should.ThrowAsync<ProcessException>(() => CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = Path.Combine(Path.GetTempPath(), "biliflow-does-not-exist.exe"),
        }));

        exception.Kind.ShouldBe(ProcessFailureKind.ExecutableNotFound);
        exception.Message.ShouldContain("未找到");
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsProcessAndReportsTimeout()
    {
        var stopwatch = Stopwatch.StartNew();

        var exception = await Should.ThrowAsync<ProcessException>(() => CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = CommandPrompt,
            Arguments = ["/c", "ping", "-n", "20", "127.0.0.1"],
            Timeout = TimeSpan.FromMilliseconds(500),
        }));

        stopwatch.Stop();
        exception.Kind.ShouldBe(ProcessFailureKind.Timeout);
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task RunAsync_Cancellation_KillsWholeProcessTreeQuickly()
    {
        var pingIdsBefore = CurrentPingProcessIds();
        using var cts = new CancellationTokenSource();
        var stopwatch = Stopwatch.StartNew();

        var runTask = CreateRunner().RunAsync(
            new ProcessRequest
            {
                ExecutablePath = CommandPrompt,
                Arguments = ["/c", "ping", "-n", "20", "127.0.0.1"],
                Timeout = TimeSpan.FromMinutes(2),
            },
            cancellationToken: cts.Token);

        await Task.Delay(400);
        await cts.CancelAsync();

        var exception = await Should.ThrowAsync<ProcessException>(() => runTask);
        stopwatch.Stop();

        exception.Kind.ShouldBe(ProcessFailureKind.Canceled);
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        // ping 是 cmd 的子进程：如果只杀 cmd 而不杀进程树，这里会残留 PING 进程。
        await Task.Delay(500);
        CurrentPingProcessIds().Except(pingIdsBefore).ShouldBeEmpty("取消后不应残留子进程");
    }

    [Fact]
    public async Task RunAsync_EmptyExecutablePath_ThrowsArgumentException()
    {
        await Should.ThrowAsync<ArgumentException>(() => CreateRunner().RunAsync(new ProcessRequest
        {
            ExecutablePath = "   ",
        }));
    }

    private static HashSet<int> CurrentPingProcessIds()
    {
        var ids = new HashSet<int>();
        foreach (var process in Process.GetProcessesByName("PING"))
        {
            using (process)
            {
                try
                {
                    ids.Add(process.Id);
                }
                catch (InvalidOperationException)
                {
                    // 进程已退出，忽略。
                }
            }
        }

        return ids;
    }
}
