namespace Aivon.ControlPlane.Persistence;

/// <summary>
/// Resolves Control Database identity references from a tenant business context.
/// Cross-database user references must never be treated as valid without tenant membership validation.
/// </summary>
public interface IIdentityReferenceResolver
{
    Task<bool> IsActiveTenantMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
}
