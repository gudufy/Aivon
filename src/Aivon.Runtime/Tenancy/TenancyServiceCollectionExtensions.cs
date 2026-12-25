using Aivon.Runtime.Tenancy;
using Aivon.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Runtime;

public static class TenancyServiceCollectionExtensions
{
    /// <summary>Registers request-scoped tenant context infrastructure.</summary>
    /// <remarks>An application must separately register its trusted ITenantResolver and database router.</remarks>
    public static IServiceCollection AddAivonTenancy(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ScopedTenantContextAccessor>();
        services.TryAddScoped<ITenantContextAccessor>(sp => sp.GetRequiredService<ScopedTenantContextAccessor>());
        services.TryAddScoped<ITenantContext>(sp => sp.GetRequiredService<ScopedTenantContextAccessor>());
        return services;
    }
}
