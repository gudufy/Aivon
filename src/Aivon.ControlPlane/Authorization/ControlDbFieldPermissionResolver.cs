using Aivon.Abstractions.Authorization;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

internal sealed class ControlDbFieldPermissionResolver(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : IFieldPermissionResolver
{
    public async ValueTask<FieldPermissionSet> ResolveAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        string entityId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty || string.IsNullOrWhiteSpace(entityId))
            return new FieldPermissionSet(tenantId, userId,
                new Dictionary<string, FieldPermission>(StringComparer.Ordinal));

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var roleIds = await db.TenantMemberRoles.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.UserId == userId && x.Status == 1 &&
                        (x.ValidFrom == null || x.ValidFrom <= now) &&
                        (x.ValidTo == null || x.ValidTo > now) &&
                        x.Membership.IsActive &&
                        x.Membership.Status == TenantMembershipStatus.Active &&
                        x.Membership.Tenant.IsActive &&
                        x.Membership.User.IsActive &&
                        x.Role.IsActive &&
                        ((x.ScopeType == "Tenant" && x.ScopeId == null) ||
                         (organizationId != null &&
                          x.ScopeType == "Organization" &&
                          x.ScopeId == organizationId &&
                          db.OrganizationMembers.Any(member =>
                              member.TenantId == tenantId &&
                              member.OrganizationId == x.ScopeId &&
                              member.UserId == userId &&
                              member.Status == 1 && member.Organization.Status == 1))))
            .Select(x => x.RoleId)
            .Distinct()
            .ToArrayAsync(cancellationToken);

        if (roleIds.Length == 0)
            return new FieldPermissionSet(tenantId, userId,
                new Dictionary<string, FieldPermission>(StringComparer.Ordinal));

        var definitions = await db.FieldPermissionDefinitions.AsNoTracking()
            .Where(x => x.TenantId == tenantId && roleIds.Contains(x.RoleId) &&
                        x.EntityId == entityId && x.IsEnabled)
            .ToListAsync(cancellationToken);

        var fields = definitions
            .GroupBy(x => x.FieldName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => new FieldPermission(
                    group.Any(x => x.CanRead),
                    group.Any(x => x.CanWrite)),
                StringComparer.Ordinal);
        return new FieldPermissionSet(tenantId, userId, fields);
    }
}
