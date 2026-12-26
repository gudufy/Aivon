using System.Security.Claims;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Tenancy;

public sealed class ClaimsTenantResolver(ControlDbContext dbContext) : ITenantResolver
{
    public async ValueTask<TenantResolution?> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (principal.Identity?.IsAuthenticated != true) return null;
        var userIdClaim = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userIdClaim, out var userId) || userId == Guid.Empty ||
            !Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId))
            return null;

        var item = await dbContext.TenantMemberships.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.IsActive && x.User.IsActive &&
                        x.UserId == userId && x.User.IsActive &&
                        x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive &&
                        x.Tenant.Storage != null && x.Tenant.Storage.Status == 1 &&
                        x.Tenant.Storage.StorageGroup.IsActive)
            .Select(x => new
            {
                TenantId = x.Tenant.Id, TenantKey = x.Tenant.Key, TenantName = x.Tenant.Name,
                GroupId = x.Tenant.Storage!.StorageGroup.Id,
                Mode = x.Tenant.Storage.StorageGroup.Mode,
                Provider = x.Tenant.Storage.StorageGroup.Provider,
                SecretReference = x.Tenant.Storage.StorageGroup.SecretReference,
                BindingVersion = x.Tenant.Storage.BindingVersion
            }).SingleOrDefaultAsync(cancellationToken);

        if (item is null || !Enum.IsDefined(typeof(TenantDatabaseMode), item.Mode) ||
            item.GroupId == Guid.Empty || item.BindingVersion < 1 ||
            !string.Equals(item.Provider, "SqlServer", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(item.SecretReference)) return null;

        return new TenantResolution(
            new TenantDescriptor(item.TenantId, item.TenantKey, item.TenantName, true),
            new TenantStorageBinding(item.TenantId, (TenantDatabaseMode)item.Mode, item.Provider,
                item.SecretReference, item.GroupId, item.BindingVersion));
    }
}
