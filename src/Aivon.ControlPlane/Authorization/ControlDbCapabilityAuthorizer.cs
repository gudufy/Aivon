using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

internal sealed class ControlDbCapabilityAuthorizer(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : ICapabilityAuthorizer
{
    public async ValueTask<bool> AuthorizeAsync(
        CapabilityDescriptor capability,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (!capability.IsEnabled ||
            string.IsNullOrWhiteSpace(capability.RequiredPermission) ||
            context.TenantId == Guid.Empty ||
            context.Actor.UserId is not Guid userId ||
            userId == Guid.Empty ||
            !context.Actor.IsAuthenticated)
            return false;

        var now = timeProvider.GetUtcNow();
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.TenantMemberRoles.AsNoTracking().AnyAsync(assignment =>
            assignment.TenantId == context.TenantId &&
            assignment.UserId == userId &&
            assignment.Status == 1 &&
            (assignment.ValidFrom == null || assignment.ValidFrom <= now) &&
            (assignment.ValidTo == null || assignment.ValidTo > now) &&
            ((assignment.ScopeType == "Tenant" && assignment.ScopeId == null) ||
             (context.OrganizationId != null &&
              assignment.ScopeType == "Organization" &&
              assignment.ScopeId == context.OrganizationId &&
              db.OrganizationMembers.Any(member =>
                  member.TenantId == assignment.TenantId &&
                  member.OrganizationId == assignment.ScopeId &&
                  member.UserId == assignment.UserId &&
                  member.Status == 1 && member.Organization.Status == 1))) &&
            assignment.Membership.IsActive &&
            assignment.Membership.Status == TenantMembershipStatus.Active &&
            assignment.Membership.Tenant.IsActive &&
            assignment.Membership.User.IsActive &&
            assignment.Role.IsActive &&
            assignment.Role.Permissions.Any(rolePermission =>
                rolePermission.Permission.Code == capability.RequiredPermission &&
                rolePermission.Permission.IsEnabled),
            cancellationToken);
    }
}
