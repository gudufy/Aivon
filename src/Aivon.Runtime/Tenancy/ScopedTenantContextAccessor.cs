using Aivon.Tenancy;

namespace Aivon.Runtime.Tenancy;

/// <summary>Default request-scoped tenant context. It never infers a tenant from client-supplied data.</summary>
public sealed class ScopedTenantContextAccessor : ITenantContextAccessor
{
    private TenantResolution? _resolution;

    public bool IsResolved => _resolution is not null;
    public TenantDescriptor? Tenant => _resolution?.Tenant;
    public TenantStorageBinding? Storage => _resolution?.Storage;

    public void Set(TenantResolution resolution)
    {
        ArgumentNullException.ThrowIfNull(resolution);

        if (resolution.Tenant.TenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID cannot be empty.", nameof(resolution));

        if (resolution.Storage.TenantId != resolution.Tenant.TenantId)
            throw new ArgumentException("Tenant and storage binding IDs do not match.", nameof(resolution));

        if (string.IsNullOrWhiteSpace(resolution.Tenant.TenantKey))
            throw new ArgumentException("Tenant key is required.", nameof(resolution));

        if (string.IsNullOrWhiteSpace(resolution.Storage.Provider) ||
            string.IsNullOrWhiteSpace(resolution.Storage.DatabaseKey))
            throw new ArgumentException("Storage provider and database key are required.", nameof(resolution));

        if (!resolution.Tenant.IsActive)
            throw new InvalidOperationException("An inactive tenant cannot be placed in the request context.");

        if (_resolution is not null)
            throw new InvalidOperationException("Tenant context has already been resolved for this scope.");

        _resolution = resolution;
    }
}
