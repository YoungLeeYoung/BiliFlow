using BiliFlow.Core.Abstractions;
using BiliFlow.Core.Models;

namespace BiliFlow.Tests.Fakes;

/// <summary>内存版设置服务，用于不触盘的 ViewModel 测试。</summary>
internal sealed class InMemorySettingsService : IAppSettingsService
{
    public InMemorySettingsService(AppSettings? initial = null)
    {
        Current = (initial ?? new AppSettings()).Normalized(@"C:\fake\downloads");
    }

    public AppSettings Current { get; private set; }

    public event EventHandler<AppSettings>? Changed;

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Current);

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Current = settings.Normalized(@"C:\fake\downloads");
        Changed?.Invoke(this, Current);
        return Task.CompletedTask;
    }
}
