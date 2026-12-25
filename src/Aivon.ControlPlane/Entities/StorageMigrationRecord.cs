namespace Aivon.ControlPlane.Entities;

/// <summary>Lifecycle state of a migration attempt for one tenant storage group.</summary>
public enum StorageMigrationStatus
{
    Pending = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3
}

/// <summary>
/// Control-plane audit record for one schema migration attempt against a storage group.
/// A new record is created for every retry; history is never overwritten.
/// </summary>
public sealed class StorageMigrationRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid StorageGroupId { get; set; }
    public Guid? DatabaseId { get; set; }
    public Guid? TenantId { get; set; }
    public string? ModuleId { get; set; }
    public string? PluginId { get; set; }
    public string? ArtifactHash { get; set; }
    public string FromVersion { get; set; } = "0";
    public required string ToVersion { get; set; }
    public StorageMigrationStatus Status { get; set; } = StorageMigrationStatus.Pending;
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastHeartbeatAt { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public Guid? WorkerId { get; set; }
    public int Attempt { get; set; } = 1;
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public required string Operator { get; set; }
    public TenantStorageGroupRecord StorageGroup { get; set; } = null!;
}
