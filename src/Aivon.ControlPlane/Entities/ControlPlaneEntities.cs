namespace Aivon.ControlPlane.Entities;

/// <summary>Global tenant record stored in the control database.</summary>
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

/// <summary>Global user identity. Authentication credentials remain in the identity provider.</summary>
public sealed class UserRecord
{
    public Guid Id { get; set; }
    public required string Subject { get; set; }
    public required string DisplayName { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<TenantMembershipRecord> Memberships { get; set; } = [];
}

/// <summary>Maps a user to a tenant; membership is checked on every tenant resolution.</summary>
public sealed class TenantMembershipRecord
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    public bool IsActive { get; set; } = true;
    public string Role { get; set; } = "Member";
    public TenantRecord Tenant { get; set; } = null!;
    public UserRecord User { get; set; } = null!;
}

/// <summary>Logical database binding. Never stores credentials or connection strings.</summary>
public sealed class TenantStorageRecord
{
    public Guid TenantId { get; set; }
    public int Mode { get; set; }
    public required string Provider { get; set; }
    public required string DatabaseKey { get; set; }
    public TenantRecord Tenant { get; set; } = null!;
}
