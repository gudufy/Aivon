using Microsoft.AspNetCore.Identity;

namespace Aivon.ControlPlane.Entities;

public sealed class TenantRecord
{
    public Guid Id { get; set; }
    public required string Key { get; set; }
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TenantStorageRecord? Storage { get; set; }
    public ICollection<TenantMembershipRecord> Memberships { get; set; } = [];
}

public sealed class UserRecord : IdentityUser<Guid>
{
    public UserRecord() => Id = Guid.CreateVersion7();

    public required string DisplayName { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public ICollection<TenantMembershipRecord> Memberships { get; set; } = [];
    public ICollection<ExternalUserMappingRecord> ExternalMappings { get; set; } = [];
    public ICollection<SessionRecord> Sessions { get; set; } = [];
}

public enum TenantMembershipStatus
{
    Invited = 0,
    Active = 1,
    Suspended = 2,
    Removed = 3
}

public sealed class TenantMembershipRecord
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public bool IsActive { get; set; } = true;
    public TenantMembershipStatus Status { get; set; } = TenantMembershipStatus.Active;
    public DateTimeOffset? JoinedAt { get; set; }
    public DateTimeOffset? LeftAt { get; set; }
    public TenantRecord Tenant { get; set; } = null!;
    public UserRecord User { get; set; } = null!;
}

public sealed class ExternalIdentityProviderRecord
{
    public Guid Id { get; set; }
    public required string Scheme { get; set; }
    public required string DisplayName { get; set; }
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<ExternalUserMappingRecord> UserMappings { get; set; } = [];
}

public sealed class ExternalUserMappingRecord
{
    public Guid Id { get; set; }
    public Guid ProviderId { get; set; }
    public Guid UserId { get; set; }
    public required string Subject { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ExternalIdentityProviderRecord Provider { get; set; } = null!;
    public UserRecord User { get; set; } = null!;
}

public sealed class SessionRecord
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? TenantId { get; set; }
    public required string SecurityStamp { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public UserRecord User { get; set; } = null!;
}

public sealed class LoginAttemptRecord
{
    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public required string UserName { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public bool Succeeded { get; set; }
    public string? FailureCode { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class SecurityAuditRecord
{
    public Guid Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public required string EventType { get; set; }
    public string? ResourceType { get; set; }
    public Guid? ResourceId { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? DetailsJson { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class TenantStorageGroupRecord
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public int Mode { get; set; }
    public required string Provider { get; set; }
    public required string SecretReference { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<TenantStorageRecord> Bindings { get; set; } = [];
    public ICollection<StorageMigrationRecord> MigrationRecords { get; set; } = [];
}

public sealed class TenantStorageRecord
{
    public Guid TenantId { get; set; }
    public Guid StorageGroupId { get; set; }
    public long BindingVersion { get; set; } = 1;
    public int Status { get; set; } = 1;
    public DateTimeOffset EffectiveAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TenantRecord Tenant { get; set; } = null!;
    public TenantStorageGroupRecord StorageGroup { get; set; } = null!;
}

public sealed class OrganizationRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ParentId { get; set; }
    public required string Name { get; set; }
    public required string Code { get; set; }
    public int Sort { get; set; }
    public int Status { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAt { get; set; }
    public TenantRecord Tenant { get; set; } = null!;
    public OrganizationRecord? Parent { get; set; }
    public ICollection<OrganizationRecord> Children { get; set; } = [];
    public ICollection<OrganizationMemberRecord> Members { get; set; } = [];
}

public sealed class OrganizationMemberRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public string? Position { get; set; }
    public bool IsPrimary { get; set; }
    public int Status { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LeftAt { get; set; }
    public OrganizationRecord Organization { get; set; } = null!;
    public TenantMembershipRecord Membership { get; set; } = null!;
}

public sealed class OrganizationRelationRecord
{
    public Guid TenantId { get; set; }
    public Guid AncestorId { get; set; }
    public Guid DescendantId { get; set; }
    public int Depth { get; set; }
}

public sealed class PermissionDefinitionRecord
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string ModuleId { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<RolePermissionRecord> RolePermissions { get; set; } = [];
}

public sealed class TenantRoleRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<RolePermissionRecord> Permissions { get; set; } = [];
    public ICollection<TenantMemberRoleRecord> Assignments { get; set; } = [];
}

public sealed class RolePermissionRecord
{
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TenantRoleRecord Role { get; set; } = null!;
    public PermissionDefinitionRecord Permission { get; set; } = null!;
}

public sealed class FieldPermissionDefinitionRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public required string EntityId { get; set; }
    public required string FieldName { get; set; }
    public bool CanRead { get; set; }
    public bool CanWrite { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TenantRoleRecord Role { get; set; } = null!;
}

public sealed class DataScopeDefinitionRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public required string ResourceType { get; set; }
    public required string PermissionCode { get; set; }
    public required string ScopeType { get; set; }
    public Guid? ScopeId { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TenantRoleRecord Role { get; set; } = null!;
}

public sealed class TenantMemberRoleRecord
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
    public string ScopeType { get; set; } = "Tenant";
    public Guid? ScopeId { get; set; }
    public DateTimeOffset? ValidFrom { get; set; }
    public DateTimeOffset? ValidTo { get; set; }
    public int Status { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TenantMembershipRecord Membership { get; set; } = null!;
    public TenantRoleRecord Role { get; set; } = null!;
}
