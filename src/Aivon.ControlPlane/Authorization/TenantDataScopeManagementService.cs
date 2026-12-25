using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

public interface ITenantDataScopeManagementService
{
    Task<Guid> SetAsync(
        Guid tenantId,
        Guid roleId,
        string resourceType,
        string permissionCode,
        string scopeType,
        Guid? scopeId = null,
        bool isEnabled = true,
        CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(
        Guid tenantId,
        Guid definitionId,
        CancellationToken cancellationToken = default);
}

internal sealed class TenantDataScopeManagementService(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : ITenantDataScopeManagementService
{
    private static readonly HashSet<string> SupportedScopes =
        new(StringComparer.Ordinal) { "Self", "Assigned", "Organization", "OrganizationTree", "Tenant" };

    public async Task<Guid> SetAsync(
        Guid tenantId,
        Guid roleId,
        string resourceType,
        string permissionCode,
        string scopeType,
        Guid? scopeId = null,
        bool isEnabled = true,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || roleId == Guid.Empty)
            throw new ArgumentException("Tenant and role IDs are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceType);
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);
        if (resourceType.Length > 160 || permissionCode.Length > 160)
            throw new ArgumentOutOfRangeException(nameof(resourceType));
        if (!SupportedScopes.Contains(scopeType) ||
            ((scopeType is "Self" or "Assigned" or "Tenant") && scopeId is not null) ||
            ((scopeType is "Organization" or "OrganizationTree") && scopeId is null))
            throw new ArgumentException("The data scope type or scope ID is invalid.");

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var roleExists = await db.TenantRoles.AnyAsync(
            x => x.TenantId == tenantId && x.Id == roleId && x.IsActive,
            cancellationToken);
        if (!roleExists)
            throw new InvalidOperationException("The role is not active in this tenant.");

        var permissionExists = await db.PermissionDefinitions.AnyAsync(
            x => x.Code == permissionCode && x.IsEnabled,
            cancellationToken);
        if (!permissionExists)
            throw new InvalidOperationException("The permission is not registered or enabled.");

        if (scopeId is Guid organizationId)
        {
            var organizationExists = await db.Organizations.AnyAsync(
                x => x.TenantId == tenantId && x.Id == organizationId && x.Status == 1,
                cancellationToken);
            if (!organizationExists)
                throw new InvalidOperationException("The data scope organization is not active in this tenant.");
        }

        var definition = await db.DataScopeDefinitions.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.RoleId == roleId &&
            x.ResourceType == resourceType && x.PermissionCode == permissionCode &&
            x.ScopeType == scopeType && x.ScopeId == scopeId,
            cancellationToken);
        if (definition is null)
        {
            definition = new DataScopeDefinitionRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                RoleId = roleId,
                ResourceType = resourceType.Trim(),
                PermissionCode = permissionCode.Trim(),
                ScopeType = scopeType,
                ScopeId = scopeId,
                IsEnabled = isEnabled,
                CreatedAt = timeProvider.GetUtcNow()
            };
            db.DataScopeDefinitions.Add(definition);
        }
        else
        {
            definition.IsEnabled = isEnabled;
        }

        await db.SaveChangesAsync(cancellationToken);
        return definition.Id;
    }

    public async Task<bool> RemoveAsync(
        Guid tenantId,
        Guid definitionId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var definition = await db.DataScopeDefinitions.SingleOrDefaultAsync(
            x => x.TenantId == tenantId && x.Id == definitionId,
            cancellationToken);
        if (definition is null) return false;
        db.DataScopeDefinitions.Remove(definition);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
