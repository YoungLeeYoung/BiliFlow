using BiliFlow.Core.Models;

namespace BiliFlow.Core.Abstractions;

/// <summary>
/// 应用设置读写。实现方需保证：加载失败时回退默认值而非抛异常；保存为原子写入。
/// </summary>
public interface IAppSettingsService
{
    /// <summary>当前生效的设置。在 <see cref="LoadAsync"/> 之前为规范化后的默认值。</summary>
    AppSettings Current { get; }

    /// <summary>读取设置；文件缺失或损坏时返回默认值。</summary>
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>保存设置（自动规范化，原子写入），成功后发布 <see cref="Changed"/>。</summary>
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    /// <summary>设置变更通知；在调用线程上触发。</summary>
    event EventHandler<AppSettings>? Changed;
}
