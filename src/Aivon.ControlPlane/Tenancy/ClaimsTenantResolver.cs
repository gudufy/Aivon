using System.Security.Claims;
using Aivon.ControlPlane.Persistence;
using Aivon.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Tenancy;

/// <summary>
/// Resolves a server-issued tenant selection claim and verifies the user's current membership.
/// The tenant claim is a selector, not authorization by itself.
/// </summary>
public sealed class ClaimsTenantResolver(ControlPlaneDbContext dbContext) : ITenantResolver
{
    public async ValueTask<TenantResolution?> ResolveAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(principal);

        if (principal.Identity?.IsAuthenticated != true)
            return null;

        var subject = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");
        var tenantClaim = principal.FindFirstValue("tenant_id");

        if (string.IsNullOrWhiteSpace(subject) ||
            !Guid.TryParse(tenantClaim, out var tenantId))
            return null;

        var membership = await dbContext.TenantMemberships
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId
                && x.IsActive
                && x.User.IsActive
                && x.User.Subject == subject
                && x.Tenant.IsActive
                && x.Tenant.Storage != null)
            .Select(x => new
            {
                TenantId = x.Tenant.Id,
                TenantKey = x.Tenant.Key,
                TenantName = x.Tenant.Name,
                StorageMode = x.Tenant.Storage!.Mode,
                StorageProvider = x.Tenant.Storage.Provider,
                StorageDatabaseKey = x.Tenant.Storage.DatabaseKey
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (membership is null ||
            !Enum.IsDefined(typeof(TenantDatabaseMode), membership.StorageMode))
            return null;

        var mode = (TenantDatabaseMode)membership.StorageMode;
        if (string.IsNullOrWhiteSpace(membership.StorageProvider) ||
            string.IsNullOrWhiteSpace(membership.StorageDatabaseKey))
            return null;

        return new TenantResolution(
            new TenantDescriptor(membership.TenantId, membership.TenantKey, membership.TenantName, true),
            new TenantStorageBinding(
                membership.TenantId,
                mode,
                membership.StorageProvider,
                membership.StorageDatabaseKey));
    }
}
