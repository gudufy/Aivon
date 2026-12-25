using Aivon.ControlPlane.Persistence;
using Aivon.ControlPlane.Tenancy;
using Aivon.Runtime;
using Aivon.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.ControlPlane;

public static class ControlPlaneServiceCollectionExtensions
{
    public static IServiceCollection AddAivonControlPlane(this IServiceCollection services, string controlDatabaseConnectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(controlDatabaseConnectionString);
        services.AddAivonTenancy();
        services.AddDbContextFactory<ControlDbContext>(options =>
            options.UseSqlServer(controlDatabaseConnectionString,
                sql => sql.MigrationsAssembly("Aivon.Migrations.Control")));
        services.AddScoped<ITenantResolver, ClaimsTenantResolver>();
        services.AddScoped<ITenantStorageResolver, ControlDbTenantStorageResolver>();
        services.AddScoped<IIdentityReferenceResolver, ControlDbIdentityReferenceResolver>();
        services.AddSingleton<ITenantConnectionStringResolver, ConfigurationTenantConnectionStringResolver>();
        services.AddScoped<ITenantDbContextFactory, TenantDbContextFactory>();
        return services;
    }
}

internal sealed class ConfigurationTenantConnectionStringResolver(IConfiguration configuration)
    : ITenantConnectionStringResolver
{
    public ValueTask<string> ResolveAsync(string secretReference, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secretReference);
        cancellationToken.ThrowIfCancellationRequested();
        var value = configuration[$"TenantStorage:Connections:{secretReference}"];
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"No connection string is configured for secret reference '{secretReference}'.");
        return ValueTask.FromResult(value);
    }
}
