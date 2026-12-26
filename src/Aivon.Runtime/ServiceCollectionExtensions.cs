using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
namespace Aivon.Runtime;
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAivon(this IServiceCollection services, Action<AivonModuleBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new AivonModuleBuilder(); configure(builder); builder.Build(services);
        services.TryAddSingleton<AivonRuntimeState>(); services.AddHostedService<AivonModuleStartupService>(); return services;
    }
}
