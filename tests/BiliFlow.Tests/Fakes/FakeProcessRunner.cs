using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Processes;

namespace BiliFlow.Tests.Fakes;

/// <summary>按委托返回预置结果的进程调用替身，并记录收到的请求。</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Func<ProcessRequest, ProcessResult> _handler;
    private readonly Func<ProcessRequest, Action<string>?, CancellationToken, Task<ProcessResult>>? _asyncHandler;

    public FakeProcessRunner(Func<ProcessRequest, ProcessResult> handler) => _handler = handler;

    /// <summary>需要模拟"边跑边输出"（例如下载进度）时使用异步处理函数。</summary>
    public FakeProcessRunner(Func<ProcessRequest, Action<string>?, CancellationToken, Task<ProcessResult>> asyncHandler)
    {
        _asyncHandler = asyncHandler;
        _handler = _ => throw new InvalidOperationException("该替身只支持异步处理函数。");
    }

    public List<ProcessRequest> Requests { get; } = [];

    public Task<ProcessResult> RunAsync(
        ProcessRequest request,
        Action<string>? onStandardOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        Requests.Add(request);

        return _asyncHandler is null
            ? Task.FromResult(_handler(request))
            : _asyncHandler(request, onStandardOutputLine, cancellationToken);
    }

    /// <summary>创建"总是成功并返回指定标准输出"的替身。</summary>
    public static FakeProcessRunner Returning(string standardOutput, int exitCode = 0)
        => new(_ => new ProcessResult(exitCode, standardOutput, string.Empty, false, TimeSpan.FromMilliseconds(10)));
}

/// <summary>固定搜索目录的替身。</summary>
internal sealed class FakeExecutableSearchPaths : IExecutableSearchPaths
{
    public FakeExecutableSearchPaths(params string[] directories) => Directories = directories;

    public IReadOnlyList<string> Directories { get; }
}
