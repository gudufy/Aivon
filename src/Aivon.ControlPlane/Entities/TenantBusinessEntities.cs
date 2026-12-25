using Aivon.ControlPlane.Persistence;
namespace Aivon.ControlPlane.Entities;
public sealed class AuditRecord : ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string CapabilityId { get; set; }
    public int ContractVersion { get; set; }
    public Guid ActorId { get; set; }
    public required string CallerType { get; set; }
    public string? CallerId { get; set; }
    public Guid CorrelationId { get; set; }
    public Guid OperationId { get; set; }
    public required string InputType { get; set; }
    public required string InputHash { get; set; }
    public required string ResultType { get; set; }
    public required string ResultStatus { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
}
public sealed class OutboxMessage : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string EventType { get; set; }
    public required string PayloadJson { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public DateTimeOffset? LastAttemptAt { get; set; }
    public Guid? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public enum CapabilityIdempotencyStatus
{
    Running = 1,
    Completed = 2
}

public sealed class CapabilityIdempotencyRecord : Aivon.ControlPlane.Persistence.ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string CapabilityId { get; set; }
    public required string IdempotencyKey { get; set; }
    public required string InputHash { get; set; }
    public CapabilityIdempotencyStatus Status { get; set; } = CapabilityIdempotencyStatus.Running;
    public required string ResultJson { get; set; }
    public required string ResultType { get; set; }
    public Guid OperationId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public sealed class AuditDataChangeRecord : ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public required string Operation { get; set; }
    public required string ChangedFieldsJson { get; set; }
    public Guid ActorId { get; set; }
    public required string CapabilityId { get; set; }
    public Guid OperationId { get; set; }
    public Guid CorrelationId { get; set; }
    public required string CallerType { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
