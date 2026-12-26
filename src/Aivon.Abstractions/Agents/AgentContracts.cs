using Aivon.Capabilities;

namespace Aivon.Agents;

public sealed record AgentCapabilityBinding(string CapabilityId, string? Purpose = null);

public sealed record AgentExecutionPolicy(
    int MaxDurationSeconds = 120,
    int MaxModelCalls = 8,
    int MaxToolCalls = 12,
    int MaxSteps = 24,
    int MaxOutputTokens = 4096,
    int MaxConcurrentTools = 1,
    int? MaxContextWindowTokens = null,
    int MaxRetries = 2);

public sealed record AgentDefinition(
    string Id,
    string Name,
    string Description,
    string Version,
    string ModelKey,
    string Instructions,
    IReadOnlyList<AgentCapabilityBinding> CapabilityBindings,
    AgentExecutionPolicy ExecutionPolicy,
    bool IsEnabled = true);

public interface IAgentRegistry
{
    AgentDefinition? Get(string agentId);
    IReadOnlyList<AgentDefinition> GetAll();
    AgentDefinition? GetVersion(string agentId, string version);
}

public sealed record AgentRunRequest(
    Guid TenantId,
    Guid ConversationId,
    Guid AgentRunId,
    Guid TurnId,
    string AgentId,
    string AgentVersion,
    string UserMessage,
    string? SessionStateJson,
    CapabilityExecutionContext ExecutionContext,
    string? LeaseOwner = null,
    long LeaseGeneration = 0,
    AgentContext? Context = null);

public enum AgentRuntimeEventType
{
    RunStarted = 1,
    TextDelta = 2,
    ToolStarted = 3,
    ToolCompleted = 4,
    MessageCompleted = 5,
    RunCompleted = 6,
    RunFailed = 7,
    RunCancelled = 8,
    RunRequiresIntervention = 9,
    RunWaitingForInput = 10,
    RunWaitingForApproval = 11,
    RunWaitingForExternalEvent = 12,
    RunPaused = 13,
    RunQueued = 14,
    RunInputReceived = 15,
    RunResumed = 16,
    ToolApprovalRequested = 17,
    RunApprovalResolved = 18,
    ExternalEventReceived = 19,
    RunRetryScheduled = 20
}

public sealed record AgentRuntimeEvent(
    AgentRuntimeEventType Type,
    string? Text = null,
    string? SessionStateJson = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    Guid? RunId = null,
    Guid? ConversationId = null,
    long? Sequence = null);

public sealed record AgentContextMessage(
    string Role,
    string Content,
    long Sequence);

/// <summary>
/// A task-scoped view of persisted conversation context. It is advisory input only;
/// authorization and business facts must still be resolved by their owning services.
/// </summary>
public sealed record AgentContext(
    string? ConversationSummary,
    string? CurrentTaskContextJson,
    IReadOnlyList<AgentContextMessage> RecentMessages,
    long LastIncludedMessageSequence,
    int EstimatedTokenCount,
    string? CurrentUserContext = null,
    string? TenantContext = null,
    string? RelevantBusinessData = null,
    string? RelevantKnowledge = null,
    IReadOnlyList<string>? AvailableCapabilities = null,
    int ModelCallsConsumed = 0,
    int StepsConsumed = 0);

public sealed record AgentContextRequest(
    Guid TenantId,
    Guid ConversationId,
    Guid OwnerUserId,
    Guid AgentRunId,
    Guid TurnId,
    int? MaxContextWindowTokens,
    int MaxOutputTokens,
    IReadOnlyList<string>? AvailableCapabilities = null,
    string? AgentInstructions = null,
    string? CurrentUserMessage = null,
    string? ModelKey = null,
    int MaxModelCalls = 8,
    int MaxSteps = 24,
    int MaxReductionDurationSeconds = 30);



public sealed record AgentContextReductionRequest(
    string ModelKey,
    string? ExistingSummary,
    IReadOnlyList<AgentContextMessage> Messages,
    int MaxOutputTokens = 512,
    int MaxReductionDurationSeconds = 30);

public interface IAgentContextReducer
{
    Task<string?> ReduceAsync(
        AgentContextReductionRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Complete, validated update to a conversation's encrypted context snapshot.</summary>
public sealed record AgentContextSnapshotUpdate(
    Guid TenantId,
    Guid ConversationId,
    Guid OwnerUserId,
    Guid AgentRunId,
    string? ConversationSummary,
    string? CurrentTaskContextJson,
    long LastSummarizedSequence);

public interface IAgentContextSnapshotWriter
{
    Task SaveAsync(
        AgentContextSnapshotUpdate update,
        CancellationToken cancellationToken = default);
}

public interface IAgentContextManager
{
    Task<AgentContext> BuildAsync(
        AgentContextRequest request,
        CancellationToken cancellationToken = default);
}

public interface IAgentRuntime
{
    IAsyncEnumerable<AgentRuntimeEvent> RunStreamingAsync(
        AgentRunRequest request,
        CancellationToken cancellationToken = default);
}
