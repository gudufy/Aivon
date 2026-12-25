using Aivon.Abstractions.Authorization;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

internal sealed class ControlDbDataScopeResolver(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : IDataScopeResolver
{
    public async ValueTask<UserDataScope> ResolveAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        string resourceType,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty ||
            string.IsNullOrWhiteSpace(resourceType) || string.IsNullOrWhiteSpace(permissionCode))
            return new UserDataScope(tenantId, userId, []);

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var assignments = await db.TenantMemberRoles.AsNoTracking()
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
                .Select(x => new { x.RoleId, x.ScopeType, x.ScopeId })
                .ToListAsync(cancellationToken);

        if (assignments.Count == 0)
            return new UserDataScope(tenantId, userId, []);

        var roleIds = assignments.Select(x => x.RoleId).Distinct().ToArray();
        var definitions = await db.DataScopeDefinitions.AsNoTracking()
            .Where(x => x.TenantId == tenantId && roleIds.Contains(x.RoleId) &&
                        x.ResourceType == resourceType &&
                        x.PermissionCode == permissionCode && x.IsEnabled)
            .ToListAsync(cancellationToken);

        var grants = new List<DataScopeGrant>();
        foreach (var definition in definitions)
        {
            var roleAssignments = assignments.Where(x => x.RoleId == definition.RoleId).ToArray();
            if (roleAssignments.Length == 0)
                continue;

            var applies = roleAssignments.Any(assignment =>
                assignment.ScopeType == "Tenant" ||
                (assignment.ScopeType == "Organization" &&
                 organizationId == assignment.ScopeId));
            if (!applies)
                continue;

            if (!Enum.TryParse<DataScopeType>(definition.ScopeType, ignoreCase: false, out var scopeType))
                continue;

            switch (scopeType)
            {
                case DataScopeType.Self:
                case DataScopeType.Assigned:
                case DataScopeType.Tenant:
                    grants.Add(new DataScopeGrant(scopeType));
                    break;

                case DataScopeType.Organization:
                    if (definition.ScopeId is Guid organizationScopeId &&
                        await IsActiveOrganizationMemberAsync(
                            db, tenantId, userId, organizationScopeId, cancellationToken))
                        grants.Add(new DataScopeGrant(scopeType, organizationScopeId));
                    break;

                case DataScopeType.OrganizationTree:
                    if (definition.ScopeId is not Guid treeRootId ||
                        !await IsActiveOrganizationMemberInTreeAsync(
                            db, tenantId, userId, treeRootId, cancellationToken))
                        break;

                    var organizationIds = await db.OrganizationRelations.AsNoTracking()
                        .Where(x => x.TenantId == tenantId && x.AncestorId == treeRootId)
                        .OrderBy(x => x.Depth)
                        .Select(x => x.DescendantId)
                        .ToListAsync(cancellationToken);
                    if (organizationIds.Count > 0)
                        grants.Add(new DataScopeGrant(scopeType, treeRootId, organizationIds));
                    break;
            }
        }

        var distinctGrants = grants
            .GroupBy(x => (x.Type, x.ScopeId))
            .Select(x => x.First())
            .ToArray();
        return new UserDataScope(tenantId, userId, distinctGrants);
    }

    private static Task<bool> IsActiveOrganizationMemberAsync(
        ControlDbContext db,
        Guid tenantId,
        Guid userId,
        Guid organizationId,
        CancellationToken cancellationToken) =>
        db.OrganizationMembers.AsNoTracking().AnyAsync(x =>
            x.TenantId == tenantId && x.OrganizationId == organizationId &&
            x.UserId == userId && x.Status == 1 && x.Organization.Status == 1 &&
            x.Membership.IsActive &&
            x.Membership.Status == TenantMembershipStatus.Active &&
            x.Membership.Tenant.IsActive &&
            x.Membership.User.IsActive,
            cancellationToken);

    private static async Task<bool> IsActiveOrganizationMemberInTreeAsync(
        ControlDbContext db,
        Guid tenantId,
        Guid userId,
        Guid rootOrganizationId,
        CancellationToken cancellationToken)
    {
        var organizationIds = await db.OrganizationRelations.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.AncestorId == rootOrganizationId)
            .Select(x => x.DescendantId)
            .ToArrayAsync(cancellationToken);
        return organizationIds.Length > 0 &&
               await db.OrganizationMembers.AsNoTracking().AnyAsync(x =>
                   x.TenantId == tenantId && organizationIds.Contains(x.OrganizationId) &&
                   x.UserId == userId && x.Status == 1 && x.Organization.Status == 1 &&
                   x.Membership.IsActive &&
                   x.Membership.Status == TenantMembershipStatus.Active &&
                   x.Membership.Tenant.IsActive &&
                   x.Membership.User.IsActive,
                   cancellationToken);
    }
}
