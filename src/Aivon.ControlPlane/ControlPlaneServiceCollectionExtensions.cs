using Aivon.ControlPlane.Persistence;
using Aivon.ControlPlane.Tenancy;
using Aivon.Runtime;
using Aivon.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.ControlPlane;

public static class ControlPlaneServiceCollectionExtensions
{
    /// <summary>
    /// Registers the control database and trusted tenant resolver.
    /// Database migrations are intentionally not executed during host startup.
    /// </summary>
    public static IServiceCollection AddAivonControlPlane(
        this IServiceCollection services,
        string controlDatabaseConnectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(controlDatabaseConnectionString))
            throw new ArgumentException("A control database connection string is required.", nameof(controlDatabaseConnectionString));

        services.AddAivonTenancy();
        services.AddDbContext<ControlPlaneDbContext>(options =>
            options.UseSqlServer(controlDatabaseConnectionString));
        services.AddScoped<ITenantResolver, ClaimsTenantResolver>();
        return services;
    }
}
