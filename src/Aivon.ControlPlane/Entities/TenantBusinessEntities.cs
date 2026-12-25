using Aivon.ControlPlane.Persistence;
namespace Aivon.ControlPlane.Entities;
public sealed class CapabilityAuditRecord : ITenantIdentifiedEntity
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
public sealed class OutboxMessage : ITenantIdentifiedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string EventType { get; set; }
    public required string PayloadJson { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public DateTimeOffset? ProcessedAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
