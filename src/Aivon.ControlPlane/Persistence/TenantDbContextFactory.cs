using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

internal sealed class TenantDbContextFactory(
    ITenantStorageResolver storageResolver,
    ITenantConnectionStringResolver connectionStrings,
    IEnumerable<ITenantModelContributor> modelContributors) : ITenantDbContextFactory
{
    public async Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        var binding = await storageResolver.ResolveAsync(tenantId, cancellationToken);
        if (binding.TenantId != tenantId) throw new InvalidOperationException("Storage binding tenant mismatch.");
        if (!string.Equals(binding.Provider, "SqlServer", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Database provider '{binding.Provider}' is not supported.");
        if (binding.StorageGroupId == Guid.Empty || binding.BindingVersion < 1 ||
            string.IsNullOrWhiteSpace(binding.SecretReference))
            throw new InvalidOperationException("Tenant storage binding is incomplete.");
        var connectionString = await connectionStrings.ResolveAsync(binding.SecretReference, cancellationToken);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Tenant database connection string is empty.");
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;
        return new TenantDbContext(options, tenantId, modelContributors);
    }
}
