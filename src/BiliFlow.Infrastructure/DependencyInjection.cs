using BiliFlow.Core.Abstractions;
using BiliFlow.Infrastructure.Settings;
using Microsoft.Extensions.DependencyInjection;
namespace BiliFlow.Infrastructure;

/// <summary>
/// Infrastructure 的依赖注入入口。App 只在组合根（Program.cs）调用一次。
/// </summary>
public static class DependencyInjection
{
    /// <summary>注册基础设施实现。</summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // 让 AddInfrastructure 自身可解析：基础设施服务依赖 ILogger<T>，
        // 而日志提供程序（Serilog）由组合根另行配置。
        services.AddLogging();

        services.AddSingleton<AppPaths>();
        services.AddSingleton<IAppPaths>(provider => provider.GetRequiredService<AppPaths>());
        services.AddSingleton<IAppSettingsService, JsonSettingsService>();

        return services;
    }
}
