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

/// <summary>Marker for any tenant-owned persistence entity.</summary>
public interface ITenantOwnedEntity
{
    Guid TenantId { get; set; }
}

/// <summary>Marker for a tenant-owned entity with a Guid primary identifier.</summary>
public interface ITenantIdentifiedEntity : ITenantOwnedEntity
{
    Guid Id { get; set; }
}

/// <summary>Marker for tenant entities that use SQL Server rowversion concurrency.</summary>
public interface ITenantRowVersionedEntity : ITenantIdentifiedEntity
{
    byte[] RowVersion { get; set; }
}
