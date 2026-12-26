using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

public interface ITenantRoleManagementService
{
    Task<Guid> CreateRoleAsync(
        Guid tenantId,
        string code,
        string name,
        IReadOnlyCollection<string> permissionCodes,
        CancellationToken cancellationToken = default);

    Task<Guid> AssignRoleAsync(
        Guid tenantId,
        Guid userId,
        Guid roleId,
        DateTimeOffset? validFrom = null,
        DateTimeOffset? validTo = null,
        CancellationToken cancellationToken = default);

    Task<Guid> AssignRoleAsync(
        Guid tenantId,
        Guid userId,
        Guid roleId,
        string scopeType,
        Guid? scopeId,
        DateTimeOffset? validFrom = null,
        DateTimeOffset? validTo = null,
        CancellationToken cancellationToken = default);

    Task<bool> RevokeRoleAsync(
        Guid tenantId,
        Guid assignmentId,
        CancellationToken cancellationToken = default);
}

internal sealed class TenantRoleManagementService(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : ITenantRoleManagementService
{
    public async Task<Guid> CreateRoleAsync(
        Guid tenantId,
        string code,
        string name,
        IReadOnlyCollection<string> permissionCodes,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(permissionCodes);

        var normalizedCode = code.Trim();
        var normalizedName = name.Trim();
        if (normalizedCode.Length > 80) throw new ArgumentOutOfRangeException(nameof(code));
        if (normalizedName.Length > 160) throw new ArgumentOutOfRangeException(nameof(name));

        var codes = permissionCodes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var tenantExists = await db.Tenants.AnyAsync(x => x.Id == tenantId && x.IsActive, cancellationToken);
        if (!tenantExists) throw new InvalidOperationException("An active tenant is required to create a role.");

        var permissions = await db.PermissionDefinitions
            .Where(x => x.IsEnabled && codes.Contains(x.Code))
            .ToListAsync(cancellationToken);
        if (permissions.Count != codes.Length)
        {
            var found = permissions.Select(x => x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = codes.Where(x => !found.Contains(x));
            throw new InvalidOperationException($"Unknown or disabled permissions: {string.Join(", ", missing)}.");
        }

        var roleId = Guid.CreateVersion7();
        var role = new TenantRoleRecord
        {
            Id = roleId,
            TenantId = tenantId,
            Code = normalizedCode,
            Name = normalizedName,
            IsSystem = false,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow()
        };
        db.TenantRoles.Add(role);
        foreach (var permission in permissions)
        {
            db.RolePermissions.Add(new RolePermissionRecord
            {
                TenantId = tenantId,
                RoleId = roleId,
                PermissionId = permission.Id,
                CreatedAt = timeProvider.GetUtcNow()
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return roleId;
    }

    public Task<Guid> AssignRoleAsync(
        Guid tenantId,
        Guid userId,
        Guid roleId,
        DateTimeOffset? validFrom = null,
        DateTimeOffset? validTo = null,
        CancellationToken cancellationToken = default) =>
        AssignRoleAsync(tenantId, userId, roleId, "Tenant", null, validFrom, validTo, cancellationToken);

    public async Task<Guid> AssignRoleAsync(
        Guid tenantId,
        Guid userId,
        Guid roleId,
        string scopeType,
        Guid? scopeId,
        DateTimeOffset? validFrom = null,
        DateTimeOffset? validTo = null,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || userId == Guid.Empty || roleId == Guid.Empty)
            throw new ArgumentException("Tenant, user, and role IDs are required.");
        if (validFrom is not null && validTo is not null && validTo <= validFrom)
            throw new ArgumentException("Role assignment end must be later than its start.");
        if (scopeType is not ("Tenant" or "Organization") ||
            (scopeType == "Tenant" && scopeId is not null) ||
            (scopeType == "Organization" && scopeId is null))
            throw new ArgumentException("Role scope must be Tenant with no ScopeId or Organization with a ScopeId.");

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var memberExists = await db.TenantMemberships.AnyAsync(x =>
            x.TenantId == tenantId && x.UserId == userId &&
            x.IsActive && x.Status == TenantMembershipStatus.Active &&
            x.Tenant.IsActive && x.User.IsActive, cancellationToken);
        if (!memberExists)
            throw new InvalidOperationException("Only an active member of the tenant can receive a role.");

        if (scopeType == "Organization")
        {
            var organizationMemberExists = await db.OrganizationMembers.AnyAsync(x =>
                x.TenantId == tenantId && x.OrganizationId == scopeId && x.UserId == userId &&
                x.Status == 1 && x.Organization.Status == 1,
                cancellationToken);
            if (!organizationMemberExists)
                throw new InvalidOperationException("The user must be an active member of the target organization.");
        }

        var roleExists = await db.TenantRoles.AnyAsync(x =>
            x.TenantId == tenantId && x.Id == roleId && x.IsActive, cancellationToken);
        if (!roleExists)
            throw new InvalidOperationException("The role is not active in the current tenant.");

        var now = timeProvider.GetUtcNow();
        var existing = await db.TenantMemberRoles.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.UserId == userId && x.RoleId == roleId &&
            x.ScopeType == scopeType && x.ScopeId == scopeId && x.Status == 1, cancellationToken);
        if (existing is not null)
        {
            existing.ValidFrom = validFrom;
            existing.ValidTo = validTo;
            await db.SaveChangesAsync(cancellationToken);
            return existing.Id;
        }

        var assignment = new TenantMemberRoleRecord
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            RoleId = roleId,
            ScopeType = scopeType,
            ScopeId = scopeId,
            Status = 1,
            ValidFrom = validFrom,
            ValidTo = validTo,
            CreatedAt = now
        };
        db.TenantMemberRoles.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        return assignment.Id;
    }

    public async Task<bool> RevokeRoleAsync(
        Guid tenantId,
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || assignmentId == Guid.Empty)
            throw new ArgumentException("Tenant and assignment IDs are required.");

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var assignment = await db.TenantMemberRoles.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.Id == assignmentId && x.Status == 1, cancellationToken);
        if (assignment is null)
            return false;

        assignment.Status = 2;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
