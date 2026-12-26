using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Organizations;

public interface ITenantOrganizationService
{
    Task<Guid> CreateAsync(
        Guid tenantId, string code, string name, Guid? parentId = null, int sort = 0,
        CancellationToken cancellationToken = default);

    Task MoveAsync(
        Guid tenantId, Guid organizationId, Guid? newParentId,
        CancellationToken cancellationToken = default);

    Task<Guid> AddMemberAsync(
        Guid tenantId, Guid organizationId, Guid userId,
        string? position = null, bool isPrimary = false,
        CancellationToken cancellationToken = default);

    Task<bool> RemoveMemberAsync(
        Guid tenantId, Guid organizationId, Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> SetPrimaryAsync(
        Guid tenantId, Guid organizationId, Guid userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetDescendantsAsync(
        Guid tenantId, Guid organizationId,
        CancellationToken cancellationToken = default);
}

internal sealed class TenantOrganizationService(
    IDbContextFactory<ControlDbContext> dbContextFactory,
    TimeProvider timeProvider) : ITenantOrganizationService
{
    public async Task<Guid> CreateAsync(
        Guid tenantId,
        string code,
        string name,
        Guid? parentId = null,
        int sort = 0,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID is required.", nameof(tenantId));
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var normalizedCode = code.Trim();
        var normalizedName = name.Trim();
        if (normalizedCode.Length > 80) throw new ArgumentOutOfRangeException(nameof(code));
        if (normalizedName.Length > 200) throw new ArgumentOutOfRangeException(nameof(name));

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (!await db.Tenants.AnyAsync(x => x.Id == tenantId && x.IsActive, cancellationToken))
            throw new InvalidOperationException("An active tenant is required.");

        if (parentId is Guid parent && !await db.Organizations.AnyAsync(
                x => x.TenantId == tenantId && x.Id == parent && x.Status == 1,
                cancellationToken))
            throw new InvalidOperationException("The parent organization is not active in this tenant.");

        var now = timeProvider.GetUtcNow();
        var organizationId = Guid.CreateVersion7();
        db.Organizations.Add(new OrganizationRecord
        {
            Id = organizationId,
            TenantId = tenantId,
            ParentId = parentId,
            Code = normalizedCode,
            Name = normalizedName,
            Sort = sort,
            Status = 1,
            CreatedAt = now
        });
        db.OrganizationRelations.Add(new OrganizationRelationRecord
        {
            TenantId = tenantId,
            AncestorId = organizationId,
            DescendantId = organizationId,
            Depth = 0
        });

        if (parentId is Guid parentOrganizationId)
        {
            var parentAncestors = await db.OrganizationRelations.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.DescendantId == parentOrganizationId)
                .ToListAsync(cancellationToken);
            foreach (var relation in parentAncestors)
            {
                db.OrganizationRelations.Add(new OrganizationRelationRecord
                {
                    TenantId = tenantId,
                    AncestorId = relation.AncestorId,
                    DescendantId = organizationId,
                    Depth = relation.Depth + 1
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return organizationId;
    }

    public async Task MoveAsync(
        Guid tenantId,
        Guid organizationId,
        Guid? newParentId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || organizationId == Guid.Empty)
            throw new ArgumentException("Tenant and organization IDs are required.");

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);
        var organization = await db.Organizations.SingleOrDefaultAsync(
            x => x.TenantId == tenantId && x.Id == organizationId && x.Status == 1,
            cancellationToken)
            ?? throw new KeyNotFoundException("The organization was not found.");

        if (newParentId == organizationId)
            throw new InvalidOperationException("An organization cannot be its own parent.");

        if (newParentId is Guid parentId)
        {
            var parentExists = await db.Organizations.AnyAsync(
                x => x.TenantId == tenantId && x.Id == parentId && x.Status == 1,
                cancellationToken);
            if (!parentExists)
                throw new InvalidOperationException("The new parent organization is not active in this tenant.");

            var createsCycle = await db.OrganizationRelations.AnyAsync(
                x => x.TenantId == tenantId &&
                     x.AncestorId == organizationId &&
                     x.DescendantId == parentId,
                cancellationToken);
            if (createsCycle)
                throw new InvalidOperationException("Moving this organization would create a hierarchy cycle.");
        }

        var descendants = await db.OrganizationRelations.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.AncestorId == organizationId)
            .ToListAsync(cancellationToken);
        var oldAncestors = await db.OrganizationRelations
            .Where(x => x.TenantId == tenantId &&
                        x.DescendantId == organizationId &&
                        x.AncestorId != organizationId)
            .ToListAsync(cancellationToken);
        var descendantIds = descendants.Select(x => x.DescendantId).ToHashSet();
        var oldAncestorIds = oldAncestors.Select(x => x.AncestorId).ToHashSet();

        var obsoleteRelations = await db.OrganizationRelations
            .Where(x => x.TenantId == tenantId &&
                        oldAncestorIds.Contains(x.AncestorId) &&
                        descendantIds.Contains(x.DescendantId))
            .ToListAsync(cancellationToken);
        db.OrganizationRelations.RemoveRange(obsoleteRelations);

        organization.ParentId = newParentId;
        organization.UpdatedAt = timeProvider.GetUtcNow();

        if (newParentId is Guid newParent)
        {
            var newAncestors = await db.OrganizationRelations.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.DescendantId == newParent)
                .ToListAsync(cancellationToken);
            foreach (var ancestor in newAncestors)
            foreach (var descendant in descendants)
            {
                db.OrganizationRelations.Add(new OrganizationRelationRecord
                {
                    TenantId = tenantId,
                    AncestorId = ancestor.AncestorId,
                    DescendantId = descendant.DescendantId,
                    Depth = ancestor.Depth + 1 + descendant.Depth
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<Guid> AddMemberAsync(
        Guid tenantId,
        Guid organizationId,
        Guid userId,
        string? position = null,
        bool isPrimary = false,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || organizationId == Guid.Empty || userId == Guid.Empty)
            throw new ArgumentException("Tenant, organization and user IDs are required.");
        if (position?.Length > 100)
            throw new ArgumentOutOfRangeException(nameof(position));

        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var membershipExists = await db.TenantMemberships.AnyAsync(x =>
            x.TenantId == tenantId && x.UserId == userId && x.IsActive &&
            x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive && x.User.IsActive,
            cancellationToken);
        if (!membershipExists)
            throw new InvalidOperationException("Only an active tenant member can join an organization.");

        var organizationExists = await db.Organizations.AnyAsync(
            x => x.TenantId == tenantId && x.Id == organizationId && x.Status == 1,
            cancellationToken);
        if (!organizationExists)
            throw new InvalidOperationException("The organization is not active in this tenant.");

        var now = timeProvider.GetUtcNow();
        if (isPrimary)
        {
            var previousPrimary = await db.OrganizationMembers.Where(x =>
                x.TenantId == tenantId && x.UserId == userId && x.IsPrimary && x.Status == 1)
                .ToListAsync(cancellationToken);
            foreach (var previous in previousPrimary)
                previous.IsPrimary = false;
            await db.SaveChangesAsync(cancellationToken);
        }

        var member = await db.OrganizationMembers.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.OrganizationId == organizationId &&
            x.UserId == userId && x.Status == 1, cancellationToken);
        if (member is null)
        {
            member = await db.OrganizationMembers.SingleOrDefaultAsync(x =>
                x.TenantId == tenantId && x.OrganizationId == organizationId &&
                x.UserId == userId, cancellationToken);
            if (member is null)
            {
                member = new OrganizationMemberRecord
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = tenantId,
                    OrganizationId = organizationId,
                    UserId = userId,
                    CreatedAt = now
                };
                db.OrganizationMembers.Add(member);
            }
            member.Status = 1;
            member.LeftAt = null;
        }

        member.Position = string.IsNullOrWhiteSpace(position) ? null : position.Trim();
        member.IsPrimary = isPrimary;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return member.Id;
    }

    public async Task<bool> RemoveMemberAsync(
        Guid tenantId,
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var member = await db.OrganizationMembers.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.OrganizationId == organizationId &&
            x.UserId == userId && x.Status == 1, cancellationToken);
        if (member is null) return false;

        member.Status = 3;
        member.IsPrimary = false;
        member.LeftAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SetPrimaryAsync(
        Guid tenantId,
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var selected = await db.OrganizationMembers.SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.OrganizationId == organizationId &&
            x.UserId == userId && x.Status == 1 &&
            x.Organization.Status == 1 && x.Membership.IsActive &&
            x.Membership.Status == TenantMembershipStatus.Active,
            cancellationToken);
        if (selected is null)
            return false;

        var memberships = await db.OrganizationMembers.Where(x =>
            x.TenantId == tenantId && x.UserId == userId && x.Status == 1)
            .ToListAsync(cancellationToken);
        foreach (var membership in memberships)
            membership.IsPrimary = false;
        await db.SaveChangesAsync(cancellationToken);

        selected.IsPrimary = true;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<IReadOnlyList<Guid>> GetDescendantsAsync(
        Guid tenantId,
        Guid organizationId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.OrganizationRelations.AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.AncestorId == organizationId)
            .OrderBy(x => x.Depth)
            .Select(x => x.DescendantId)
            .ToListAsync(cancellationToken);
    }
}
