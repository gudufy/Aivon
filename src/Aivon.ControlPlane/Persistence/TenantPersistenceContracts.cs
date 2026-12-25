using Aivon.Tenancy;

namespace Aivon.ControlPlane.Persistence;

public interface ITenantStorageResolver
{
    Task<TenantStorageBinding> ResolveAsync(Guid tenantId, CancellationToken cancellationToken);
}

public interface ITenantConnectionStringResolver
{
    ValueTask<string> ResolveAsync(string secretReference, CancellationToken cancellationToken);
}

public interface ITenantDbContextFactory
{
    Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken);
}

public interface ITenantOwnedEntity
{
    Guid TenantId { get; set; }
}
