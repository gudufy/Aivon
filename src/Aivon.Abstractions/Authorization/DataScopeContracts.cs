using Aivon.Capabilities;

namespace Aivon.Abstractions.Authorization;

public enum DataScopeType
{
    Self = 1,
    Assigned = 2,
    Organization = 3,
    OrganizationTree = 4,
    Tenant = 5
}

public sealed record DataScopeGrant(
    DataScopeType Type,
    Guid? ScopeId = null,
    IReadOnlyList<Guid>? OrganizationIds = null);

public sealed record UserDataScope(
    Guid TenantId,
    Guid UserId,
    IReadOnlyList<DataScopeGrant> Grants)
{
    public bool IsConfigured => Grants.Count > 0;
}

public interface IDataScopeResolver
{
    ValueTask<UserDataScope> ResolveAsync(
        Guid tenantId,
        Guid userId,
        Guid? organizationId,
        string resourceType,
        string permissionCode,
        CancellationToken cancellationToken = default);
}

public interface IResourceDataScopePolicy<TResource>
{
    IQueryable<TResource> Apply(IQueryable<TResource> query, UserDataScope scope);
    bool Allows(TResource resource, UserDataScope scope);
}

public interface IResourceAuthorizationService
{
    ValueTask<bool> AuthorizeAsync<TResource>(
        CapabilityExecutionContext context,
        TResource resource,
        string resourceType,
        string permissionCode,
        CancellationToken cancellationToken = default);
}
