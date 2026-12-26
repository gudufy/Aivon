using Aivon.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

internal sealed class ControlDbTenantStorageResolver(ControlDbContext db) : ITenantStorageResolver
{
    public async Task<TenantStorageBinding> ResolveAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        var item = await db.TenantStorageBindings.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.Status == 1 && x.Tenant.IsActive && x.StorageGroup.IsActive)
            .Select(x => new
            {
                x.TenantId, x.StorageGroupId, x.BindingVersion, x.StorageGroup.Mode,
                x.StorageGroup.Provider, x.StorageGroup.SecretReference
            }).SingleOrDefaultAsync(cancellationToken);
        if (item is null) throw new InvalidOperationException($"Tenant '{tenantId}' has no active storage binding.");
        if (!Enum.IsDefined(typeof(TenantDatabaseMode), item.Mode) ||
            !string.Equals(item.Provider, "SqlServer", StringComparison.OrdinalIgnoreCase) ||
            item.StorageGroupId == Guid.Empty || item.BindingVersion < 1 ||
            string.IsNullOrWhiteSpace(item.SecretReference))
            throw new InvalidOperationException($"Tenant '{tenantId}' has an unsupported or invalid storage binding.");
        if ((TenantDatabaseMode)item.Mode == TenantDatabaseMode.Dedicated &&
            await db.TenantStorageBindings.CountAsync(x => x.StorageGroupId == item.StorageGroupId && x.Status == 1, cancellationToken) != 1)
            throw new InvalidOperationException("A Dedicated storage group must be bound to exactly one active tenant.");
        return new TenantStorageBinding(item.TenantId, (TenantDatabaseMode)item.Mode, item.Provider,
            item.SecretReference, item.StorageGroupId, item.BindingVersion);
    }
}
