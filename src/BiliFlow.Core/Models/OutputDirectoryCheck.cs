namespace BiliFlow.Core.Models;

/// <summary>输出目录校验结果。</summary>
/// <param name="IsValid">目录是否可用。</param>
/// <param name="Message">不可用时的可读原因（可直接展示）。</param>
/// <param name="Error">不可用时对应的领域错误；可用时为空。</param>
public sealed record OutputDirectoryCheck(bool IsValid, string? Message, AppError? Error)
{
    /// <summary>校验通过。</summary>
    public static OutputDirectoryCheck Ok { get; } = new(true, null, null);

    /// <summary>校验失败。</summary>
    public static OutputDirectoryCheck Fail(AppError error) => new(false, error.UserMessage, error);
}
