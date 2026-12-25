using Aivon.ControlPlane.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.ControlPlane;

/// <summary>
/// Registers explicit tenant database migration execution. Call this only from a
/// deployment job or dedicated migration worker, not from the regular web host.
/// </summary>
public static class TenantMigrationServiceCollectionExtensions
{
    public static IServiceCollection AddAivonTenantDatabaseMigrationExecution(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ITenantDatabaseMigrator, TenantDatabaseMigrator>();
        services.AddScoped<ITenantDatabaseMigrationBatchRunner, TenantDatabaseMigrationBatchRunner>();
        return services;
    }
}
