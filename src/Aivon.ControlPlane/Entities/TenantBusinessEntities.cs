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

public enum CapabilityApprovalStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Expired = 4,
    Cancelled = 5,
    Executing = 6,
    Executed = 7
}

public sealed class CapabilityApprovalRequest : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string CapabilityId { get; set; }
    public int ContractVersion { get; set; }
    public Guid InitiatorId { get; set; }
    public Guid? ApproverId { get; set; }
    public Guid? AgentRunId { get; set; }
    public Guid? ConversationId { get; set; }
    public Guid OperationId { get; set; }
    public required string ParametersSnapshot { get; set; }
    public required string ParametersHash { get; set; }
    public string? IdempotencyKey { get; set; }
    public required string ApprovalPermission { get; set; }
    public bool AllowSelfApproval { get; set; }
    public CapabilityApprovalStatus Status { get; set; } = CapabilityApprovalStatus.Pending;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset? ExecutedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public ICollection<CapabilityApprovalAction> Actions { get; set; } = new List<CapabilityApprovalAction>();
}

public sealed class CapabilityApprovalAction : ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ApprovalId { get; set; }
    public required string ActionType { get; set; }
    public Guid ActorId { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public CapabilityApprovalRequest Approval { get; set; } = null!;
}


public enum FormInstanceStatus
{
    Draft = 1,
    Editing = 2,
    Validating = 3,
    Invalid = 4,
    ReadyForReview = 5,
    WaitingForApproval = 6,
    Submitted = 7,
    Cancelled = 8,
    Expired = 9
}

/// <summary>Tenant-scoped persisted draft; never represents committed business data.</summary>
public sealed class FormInstance : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public required string FormDefinitionId { get; set; }
    public int FormVersion { get; set; }
    public Guid OwnerUserId { get; set; }
    public Guid? ConversationId { get; set; }
    public Guid? AgentRunId { get; set; }
    public Guid? ArtifactId { get; set; }
    public Guid? BusinessObjectId { get; set; }
    public FormInstanceStatus Status { get; set; } = FormInstanceStatus.Draft;
    public required string FormDataJson { get; set; }
    public int DataVersion { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}


public enum AIConversationStatus
{
    Active = 1,
    Archived = 2,
    Deleted = 3
}

public enum AIConversationMessageRole
{
    System = 1,
    User = 2,
    Assistant = 3,
    Tool = 4
}

public enum AIConversationContentType
{
    Text = 1,
    ToolResult = 2,
    SystemNotice = 3,
    ApprovalNotice = 4,
    UIBlock = 5,
    FileReference = 6
}

public enum AIAgentRunStatus
{
    Pending = 1,
    Queued = 2,
    Running = 3,
    WaitingForInput = 4,
    WaitingForApproval = 5,
    WaitingForExternalEvent = 6,
    Paused = 7,
    Succeeded = 8,
    Failed = 9,
    CancelRequested = 10,
    Cancelled = 11,
    Expired = 12,
    RequiresIntervention = 13
}

public enum AIAgentToolCallStatus
{
    Proposed = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
    PendingApproval = 5,
    Cancelled = 6
}

public sealed class AIConversation : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid OwnerUserId { get; set; }
    public required string AgentId { get; set; }
    public string? Title { get; set; }
    public AIConversationStatus Status { get; set; } = AIConversationStatus.Active;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public DateTimeOffset? LastMessageAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class AIConversationMessage : ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid TurnId { get; set; }
    public long Sequence { get; set; }
    public AIConversationMessageRole Role { get; set; }
    public AIConversationContentType ContentType { get; set; } = AIConversationContentType.Text;
    public required string Content { get; set; }
    public string? MetadataJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AIAgentSession : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public required string AgentId { get; set; }
    public required string AgentVersion { get; set; }
    public required string ModelKey { get; set; }
    public string? AgentSessionId { get; set; }
    public required string SessionStateJson { get; set; }
    public Guid? LastAgentRunId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// Tenant-scoped, encrypted conversation summary and structured active-task snapshot.
/// This is distinct from the opaque MAF AgentSession state.
/// </summary>
public sealed class AIAgentContextSnapshot : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public AIConversation Conversation { get; set; } = null!;
    public string? ConversationSummaryProtected { get; set; }
    public string? CurrentTaskContextProtected { get; set; }
    public long LastSummarizedSequence { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class AIAgentRun : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid TurnId { get; set; }
    public Guid? AgentSessionId { get; set; }
    public Guid? WorkflowRunId { get; set; }
    public required string AgentId { get; set; }
    public required string AgentVersion { get; set; }
    public required string ModelKey { get; set; }
    public Guid InitiatorUserId { get; set; }
    public Guid? OrganizationId { get; set; }
    public AIAgentRunStatus Status { get; set; } = AIAgentRunStatus.Pending;
    public string? CurrentStep { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancellationRequestedAt { get; set; }
    public int RetryCount { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public long LastEventSequence { get; set; }
    public int Version { get; set; } = 1;
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>Worker lease metadata kept separate from AgentRun state to avoid heartbeat rowversion conflicts.</summary>
public sealed class AIAgentRunLock : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid AgentRunId { get; set; }
    public AIAgentRun AgentRun { get; set; } = null!;
    public string? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public DateTimeOffset? LastHeartbeatAt { get; set; }
    public long Generation { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class AIAgentRunEvent : ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid AgentRunId { get; set; }
    public long Sequence { get; set; }
    public required string EventType { get; set; }
    public required string PayloadJson { get; set; }
    public string? EventSource { get; set; }
    public string? DeduplicationKey { get; set; }
    public string? PayloadHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AIAgentRunUsage : ITenantIdentifiedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid AgentRunId { get; set; }
    public long Sequence { get; set; }
    public required string ModelKey { get; set; }
    public string? ProviderModelId { get; set; }
    public long? InputTokenCount { get; set; }
    public long? OutputTokenCount { get; set; }
    public long? TotalTokenCount { get; set; }
    public long? CachedInputTokenCount { get; set; }
    public long? ReasoningTokenCount { get; set; }
    public string? AdditionalCountsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AIAgentToolCall : ITenantRowVersionedEntity, IAuditExcludedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid TenantId { get; set; }
    public Guid AgentRunId { get; set; }
    public required string ToolCallId { get; set; }
    public required string CapabilityId { get; set; }
    public AIAgentToolCallStatus Status { get; set; } = AIAgentToolCallStatus.Proposed;
    public required string InputJson { get; set; }
    public string? ResultJson { get; set; }
    public Guid? OperationId { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
