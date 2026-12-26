using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Authorization;

public interface ITenantFieldPermissionManagementService
{
    Task<Guid> SetAsync(
        Guid tenantId,
        Guid roleId,
        string entityId,
        string fieldName,
        bool canRead,
        bool canWrite,
        CancellationToken cancellationToken = default);

    Task<bool> RemoveAsync(
        Guid tenantId,
        Guid definitionId,
        CancellationToken cancellationToken = default);
}

internal sealed class TenantFieldPermissionManagementService(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : ITenantFieldPermissionManagementService
{
    public async Task<Guid> SetAsync(
        Guid tenantId,
        Guid roleId,
        string entityId,
        string fieldName,
        bool canRead,
        bool canWrite,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || roleId == Guid.Empty)
            throw new ArgumentException("Tenant and role IDs are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        if (entityId.Length > 160 || fieldName.Length > 160)
            throw new ArgumentOutOfRangeException(nameof(fieldName));
        if (!canRead && !canWrite)
            throw new ArgumentException("At least one field permission must be granted.");

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var roleExists = await db.TenantRoles.AnyAsync(
            x => x.TenantId == tenantId && x.Id == roleId && x.IsActive,
            cancellationToken);
        if (!roleExists)
            throw new InvalidOperationException("The role is not active in this tenant.");

        var definition = await db.FieldPermissionDefinitions.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.RoleId == roleId &&
            x.EntityId == entityId && x.FieldName == fieldName,
            cancellationToken);
        if (definition is null)
        {
            definition = new FieldPermissionDefinitionRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                RoleId = roleId,
                EntityId = entityId.Trim(),
                FieldName = fieldName.Trim(),
                CanRead = canRead,
                CanWrite = canWrite,
                IsEnabled = true,
                CreatedAt = timeProvider.GetUtcNow()
            };
            db.FieldPermissionDefinitions.Add(definition);
        }
        else
        {
            definition.CanRead = canRead;
            definition.CanWrite = canWrite;
            definition.IsEnabled = true;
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
        var definition = await db.FieldPermissionDefinitions.SingleOrDefaultAsync(
            x => x.TenantId == tenantId && x.Id == definitionId,
            cancellationToken);
        if (definition is null) return false;
        db.FieldPermissionDefinitions.Remove(definition);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
