using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Organizations;
using Aivon.ControlPlane.Persistence;
using Aivon.ControlPlane.Capabilities;
using Aivon.Abstractions.Authorization;
using Aivon.ControlPlane.Authorization;
using Aivon.ControlPlane.Tenancy;
using Aivon.Runtime;
using Aivon.Tenancy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.ControlPlane;

public static class ControlPlaneServiceCollectionExtensions
{
    public static IServiceCollection AddAivonControlPlane(this IServiceCollection services, string controlDatabaseConnectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(controlDatabaseConnectionString);
        services.AddAivonTenancy();
        services.AddDataProtection().SetApplicationName("Aivon");
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<ControlDbContext>(options =>
            options.UseSqlServer(controlDatabaseConnectionString,
                sql => sql.MigrationsAssembly("Aivon.Migrations.Control")));
        services.AddIdentityCore<UserRecord>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddRoles<IdentityRole<Guid>>()
        .AddEntityFrameworkStores<ControlDbContext>()
        .AddSignInManager()
        .AddDefaultTokenProviders();
        services.AddScoped<ITenantResolver, ClaimsTenantResolver>();
        services.AddScoped<ITenantStorageResolver, ControlDbTenantStorageResolver>();
        services.AddScoped<IIdentityReferenceResolver, ControlDbIdentityReferenceResolver>();
        services.AddSingleton<ITenantConnectionStringResolver, ConfigurationTenantConnectionStringResolver>();
        services.AddScoped<ITenantDbContextFactory, TenantDbContextFactory>();
        services.Replace(ServiceDescriptor.Scoped<ICapabilityAuthorizer, ControlDbCapabilityAuthorizer>());
        services.Replace(ServiceDescriptor.Scoped<ICapabilityTransactionBehavior, TenantCapabilityTransactionBehavior>());
        services.Replace(ServiceDescriptor.Scoped<ICapabilityApprovalService, TenantCapabilityApprovalService>());
        services.AddScoped<IPermissionDefinitionSynchronizer, PermissionDefinitionSynchronizer>();
        services.AddScoped<ITenantOrganizationService, TenantOrganizationService>();
        services.AddScoped<IDataScopeResolver, ControlDbDataScopeResolver>();
        services.AddScoped<IResourceAuthorizationService, ResourceAuthorizationService>();
        services.AddScoped<ITenantDataScopeManagementService, TenantDataScopeManagementService>();
        services.AddScoped<IFieldPermissionResolver, ControlDbFieldPermissionResolver>();
        services.AddScoped<ITenantFieldPermissionManagementService, TenantFieldPermissionManagementService>();
        services.AddScoped<ITenantRoleManagementService, TenantRoleManagementService>();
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
