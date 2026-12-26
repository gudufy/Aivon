using Aivon.Capabilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Crm;

public static class CrmServiceCollectionExtensions
{
    public static IServiceCollection AddAivonCrm(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddAivonCapabilities();
        new CrmModule().ConfigureServices(services);
        return services;
    }
}
