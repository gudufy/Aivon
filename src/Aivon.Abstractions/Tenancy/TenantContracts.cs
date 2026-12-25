using System.Security.Claims;

namespace Aivon.Tenancy;

public enum TenantDatabaseMode { Shared = 1, Dedicated = 2 }

public sealed record TenantDescriptor(Guid TenantId, string TenantKey, string DisplayName, bool IsActive);

/// <summary>Server-side storage binding. SecretReference is resolved server-side and is never a connection string.</summary>
public sealed record TenantStorageBinding(
    Guid TenantId,
    TenantDatabaseMode Mode,
    string Provider,
    string SecretReference,
    Guid StorageGroupId = default,
    long BindingVersion = 1);

public sealed record TenantResolution(TenantDescriptor Tenant, TenantStorageBinding Storage);

public interface ITenantContext
{
    bool IsResolved { get; }
    TenantDescriptor? Tenant { get; }
    TenantStorageBinding? Storage { get; }
}

public interface ITenantContextAccessor : ITenantContext
{
    void Set(TenantResolution resolution);
}

public interface ITenantResolver
{
    ValueTask<TenantResolution?> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default);
}
