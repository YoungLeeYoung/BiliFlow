using BiliFlow.Core.Abstractions;
using BiliFlow.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace BiliFlow.Tests.Infrastructure;

public sealed class InfrastructureRegistrationTests
{
    [Fact]
    public void AddInfrastructure_ResolvesCoreAbstractions()
    {
        var services = new ServiceCollection();

        services.AddInfrastructure();

        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IAppPaths>().ShouldNotBeNull();
        provider.GetRequiredService<IAppSettingsService>().ShouldNotBeNull();
    }

    [Fact]
    public void AddInfrastructure_RegistersAppPathsAsSingleton()
    {
        var services = new ServiceCollection();
        services.AddInfrastructure();

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAppPaths>().ShouldBeSameAs(provider.GetRequiredService<IAppPaths>());
    }
}
