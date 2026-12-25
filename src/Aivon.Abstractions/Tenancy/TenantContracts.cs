using System.Security.Claims;

namespace Aivon.Tenancy;

/// <summary>Physical storage strategy assigned to a tenant by the control plane.</summary>
public enum TenantDatabaseMode
{
    Shared = 1,
    Dedicated = 2
}

/// <summary>Resolved tenant identity. This value must be created by trusted server-side resolution.</summary>
public sealed record TenantDescriptor(
    Guid TenantId,
    string TenantKey,
    string DisplayName,
    bool IsActive);

/// <summary>Non-secret reference to a tenant database configuration in the control plane.</summary>
/// <remarks>Database credentials must be retrieved from a secret provider, not stored in this contract.</remarks>
public sealed record TenantStorageBinding(
    Guid TenantId,
    TenantDatabaseMode Mode,
    string Provider,
    string DatabaseKey);

/// <summary>Tenant and storage information resolved for the current request.</summary>
public sealed record TenantResolution(
    TenantDescriptor Tenant,
    TenantStorageBinding Storage);

/// <summary>Read-only tenant context available to request-scoped application services.</summary>
public interface ITenantContext
{
    bool IsResolved { get; }
    TenantDescriptor? Tenant { get; }
    TenantStorageBinding? Storage { get; }
}

/// <summary>Request-scoped context populated only after server-side tenant resolution.</summary>
public interface ITenantContextAccessor : ITenantContext
{
    void Set(TenantResolution resolution);
}

/// <summary>Resolves tenant membership and storage binding from trusted server-side identity.</summary>
public interface ITenantResolver
{
    ValueTask<TenantResolution?> ResolveAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default);
}

/// <summary>Resolves a database target from a control-plane storage binding.</summary>
/// <remarks>Implementations must fail closed when a mode/provider is unsupported.</remarks>
public interface ITenantDatabaseRouter
{
    ValueTask<TenantDatabaseTarget> ResolveAsync(
        TenantStorageBinding binding,
        CancellationToken cancellationToken = default);
}

/// <summary>A resolved logical database target. Connection secrets are deliberately excluded.</summary>
public sealed record TenantDatabaseTarget(
    TenantDatabaseMode Mode,
    string Provider,
    string DatabaseKey);
