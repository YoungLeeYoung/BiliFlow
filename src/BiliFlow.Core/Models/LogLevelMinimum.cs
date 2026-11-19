namespace BiliFlow.Core.Models;

/// <summary>
/// 最低日志级别。Core 不引用 Microsoft.Extensions.Logging，因此自定义此枚举，
/// 由 Infrastructure 映射到 Serilog 的 <c>LogEventLevel</c>。
/// </summary>
public enum LogLevelMinimum
{
    /// <summary>调试（开发期使用）。</summary>
    Debug,

    /// <summary>信息（默认）。</summary>
    Information,

    /// <summary>仅警告与错误。</summary>
    Warning,

    /// <summary>仅错误。</summary>
    Error,
}
