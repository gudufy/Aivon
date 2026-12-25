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

public sealed class UserRecord
{
    public Guid Id { get; set; }
    public required string Subject { get; set; }
    public required string DisplayName { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<TenantMembershipRecord> Memberships { get; set; } = [];
}

public sealed class TenantMembershipRecord
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public bool IsActive { get; set; } = true;
    public string Role { get; set; } = "Member";
    public TenantRecord Tenant { get; set; } = null!;
    public UserRecord User { get; set; } = null!;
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
