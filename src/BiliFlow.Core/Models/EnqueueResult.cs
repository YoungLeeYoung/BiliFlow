namespace BiliFlow.Core.Models;

/// <summary>只有成功接收的任务才有 ID。</summary>
public sealed record EnqueueResult(Guid? Id, string? Error = null, bool Duplicate = false);
