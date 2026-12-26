using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Tenancy;

internal sealed class ControlDbIdentityReferenceResolver(ControlDbContext controlDb) : IIdentityReferenceResolver
{
    public Task<bool> IsActiveTenantMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty)
            return Task.FromResult(false);

        return controlDb.TenantMemberships.AsNoTracking().AnyAsync(
            membership =>
                membership.TenantId == tenantId &&
                membership.UserId == userId &&
                membership.IsActive &&
                membership.Status == TenantMembershipStatus.Active &&
                membership.Tenant.IsActive &&
                membership.User.IsActive,
            cancellationToken);
    }
}
