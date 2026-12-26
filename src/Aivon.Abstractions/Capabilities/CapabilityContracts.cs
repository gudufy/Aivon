using System.Text.Json;

namespace Aivon.Capabilities;

public sealed record CapabilityDescriptor(
    string Id,
    string Name,
    string Description,
    int Version = 1,
    string? RequiredPermission = null,
    CapabilityRiskLevel RiskLevel = CapabilityRiskLevel.Low)
{
    public CapabilityKind Kind { get; init; } = CapabilityKind.Command;
    public CapabilityExposure Exposure { get; init; } = CapabilityExposure.UI;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
    public int MaxInputBytes { get; init; } = 64 * 1024;
    public bool IsEnabled { get; init; } = true;
    public bool RequiresTenant { get; init; } = true;
    public bool RequiresAuthenticatedActor { get; init; } = true;
    public bool RequiresApproval { get; init; }
    public ApprovalPolicyType ApprovalPolicy { get; init; } = ApprovalPolicyType.None;
    public string ApprovalPermission { get; init; } = "capability.approval.approve";
    public TimeSpan ApprovalExpiresAfter { get; init; } = TimeSpan.FromMinutes(30);
    public bool AllowSelfApproval { get; init; }
    public bool RequiresIdempotencyKey { get; init; }
}

public enum CapabilityRiskLevel { Low, Medium, High, Critical }
public enum ApprovalPolicyType { None, Always, Conditional }
public enum CapabilityKind { Query, Command, Workflow, AgentTool }
public enum CapabilityCallerType { UI, Agent, MCP, API, Workflow, System }

[Flags]
public enum CapabilityExposure
{
    None = 0,
    UI = 1,
    Agent = 2,
    MCP = 4,
    API = 8,
    Workflow = 16,
    System = 32,
    All = UI | Agent | MCP | API | Workflow | System
}

public sealed record ActorContext(
    Guid? UserId,
    string? ExternalSubject,
    string? DisplayName,
    bool IsAuthenticated);

public sealed record CallerContext(
    CapabilityCallerType Type,
    string? ClientId = null,
    string? AgentId = null,
    string? ToolId = null);

public sealed record CapabilityExecutionContext(
    Guid TenantId,
    Guid ActorId,
    string Caller,
    Guid CorrelationId)
{
    public ActorContext Actor { get; init; } =
        new(ActorId == Guid.Empty ? null : ActorId, null, null, ActorId != Guid.Empty);
    public CallerContext CallerContext { get; init; } = new(ParseCaller(Caller));
    public Guid? OrganizationId { get; init; }
    public Guid? ConversationId { get; init; }
    public Guid? AgentRunId { get; init; }
    public Guid? ApprovalId { get; init; }
    public string? IdempotencyKey { get; init; }

    public CapabilityExecutionContext(
        Guid tenantId,
        ActorContext actor,
        CallerContext caller,
        Guid correlationId)
        : this(tenantId, actor.UserId ?? Guid.Empty, caller.Type.ToString(), correlationId)
    {
        Actor = actor;
        CallerContext = caller;
    }

    private static CapabilityCallerType ParseCaller(string caller) =>
        Enum.TryParse<CapabilityCallerType>(caller, true, out var type)
            ? type
            : CapabilityCallerType.UI;
}

public sealed record CapabilityInvocation(
    string CapabilityId,
    int ContractVersion,
    JsonElement Arguments,
    string? IdempotencyKey = null);

public enum CapabilityResultStatus { Succeeded, Rejected, PendingApproval, Failed, Conflict }

public sealed record CapabilityError(string Code, string Message, string? Field = null);

public sealed record CapabilityResult(
    CapabilityResultStatus Status,
    Guid OperationId,
    Guid? ApprovalId,
    JsonElement? Data,
    IReadOnlyList<CapabilityError> Errors,
    Guid CorrelationId);

public sealed record CapabilityApprovalRequestResult(Guid ApprovalId, DateTimeOffset ExpiresAt);

public sealed record CapabilityApprovalSnapshot(
    Guid ApprovalId,
    string CapabilityId,
    int ContractVersion,
    string ParametersSnapshot,
    string ParametersHash,
    Guid OperationId,
    Guid InitiatorId,
    string? IdempotencyKey);

public sealed class CapabilityApprovalRequiredException(Guid approvalId, Guid operationId)
    : Exception($"Capability execution requires approval '{approvalId}'.")
{
    public Guid ApprovalId { get; } = approvalId;
    public Guid OperationId { get; } = operationId;
}

public interface ICapabilityApprovalPolicyEvaluator
{
    ValueTask<bool> RequiresApprovalAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken);
}

public interface ICapabilityApprovalService
{
    ValueTask<CapabilityApprovalRequestResult> CreateRequestAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        CancellationToken cancellationToken);

    ValueTask<CapabilityApprovalSnapshot> GetApprovedSnapshotAsync(
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken);

    ValueTask ApproveAsync(
        Guid approvalId,
        string? comment,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken);

    ValueTask MarkExecutedAsync(
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken);

    ValueTask RejectAsync(
        Guid approvalId,
        string? comment,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken);

    ValueTask CancelAsync(
        Guid approvalId,
        string? comment,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken);
}

public interface ICapabilityHandler<in TInput, TOutput>
{
    ValueTask<TOutput> HandleAsync(TInput input, CapabilityExecutionContext context, CancellationToken cancellationToken);
}

public interface ICapabilityAuthorizer
{
    ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken);
}

public interface ICapabilityExecutor
{
    ValueTask<TOutput> ExecuteAsync<TInput, TOutput>(
        string capabilityId,
        TInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default);

    ValueTask<CapabilityResult> ExecuteAsync(
        CapabilityInvocation invocation,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default);

    ValueTask<CapabilityResult> ExecuteApprovedAsync(
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default);
}

/// <summary>Begins the tenant-database transaction boundary for a command capability.</summary>
public interface ICapabilityTransactionBehavior
{
    ValueTask<ICapabilityTransactionScope> BeginAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        CancellationToken cancellationToken);
}

/// <summary>Commits business changes together with audit and outbox records.</summary>
public interface ICapabilityTransactionScope : IAsyncDisposable
{
    bool IsReplay { get; }
    Guid? ReplayOperationId { get; }
    object? GetReplayResult(Type resultType);
    Task CommitAsync(object? result, CancellationToken cancellationToken);
}

public sealed class CapabilityIdempotencyConflictException(string message) : Exception(message);

public sealed class CapabilityConcurrencyException(string message) : Exception(message);

