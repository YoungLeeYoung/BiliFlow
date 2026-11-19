using BiliFlow.Core.Models;

namespace BiliFlow.Core;

/// <summary>探测/下载过程中可直接展示给用户的领域异常。</summary>
public sealed class BiliFlowException : Exception
{
    /// <summary>创建异常。</summary>
    public BiliFlowException(AppError error, string? technicalDetail = null, Exception? innerException = null)
        : base(error.UserMessage, innerException)
    {
        Error = error;
        TechnicalDetail = technicalDetail;
    }

    /// <summary>领域错误（错误码 + 用户文案 + 是否可重试）。</summary>
    public AppError Error { get; }

    /// <summary>技术细节（stderr 摘要等），只写日志，不直接展示给用户。</summary>
    public string? TechnicalDetail { get; }
}
