using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Aivon.Agents.Runtime;

public sealed record AgentModelUsageSnapshot(
    string? ProviderModelId,
    long? InputTokenCount,
    long? OutputTokenCount,
    long? TotalTokenCount,
    long? CachedInputTokenCount,
    long? ReasoningTokenCount,
    string? AdditionalCountsJson);

/// <summary>
/// Carries approval and model usage signals from the Agent runtime to the enclosing
/// worker execution. The service is scoped to one AgentRun attempt.
/// </summary>
public sealed class AgentRunExecutionSignals
{
    private readonly object sync = new();
    private readonly ConcurrentQueue<AgentModelUsageSnapshot> modelUsage = new();
    private bool approvalInvocationInProgress;
    private Guid? pendingApprovalId;
    private string? pendingApprovalPrompt;

    public Guid? PendingApprovalId
    {
        get
        {
            lock (sync)
                return pendingApprovalId;
        }
    }

    public string? PendingApprovalPrompt
    {
        get
        {
            lock (sync)
                return pendingApprovalPrompt;
        }
    }

    public bool TryBeginApprovalInvocation()
    {
        lock (sync)
        {
            if (approvalInvocationInProgress || pendingApprovalId is not null)
                return false;
            approvalInvocationInProgress = true;
            return true;
        }
    }

    public void CompleteApprovalInvocation(Guid? approvalId, string? prompt)
    {
        lock (sync)
        {
            if (!approvalInvocationInProgress)
                throw new InvalidOperationException("No approval invocation is in progress.");
            approvalInvocationInProgress = false;
            if (approvalId is Guid id && id != Guid.Empty)
            {
                pendingApprovalId = id;
                pendingApprovalPrompt = prompt;
            }
        }
    }

    public void RecordModelUsage(string? providerModelId, UsageDetails usage)
    {
        ArgumentNullException.ThrowIfNull(usage);
        if (usage.InputTokenCount is null &&
            usage.OutputTokenCount is null &&
            usage.TotalTokenCount is null &&
            usage.CachedInputTokenCount is null &&
            usage.ReasoningTokenCount is null &&
            (usage.AdditionalCounts is null || usage.AdditionalCounts.Count == 0))
            return;

        modelUsage.Enqueue(new AgentModelUsageSnapshot(
            providerModelId,
            usage.InputTokenCount,
            usage.OutputTokenCount,
            usage.TotalTokenCount,
            usage.CachedInputTokenCount,
            usage.ReasoningTokenCount,
            usage.AdditionalCounts is { Count: > 0 }
                ? JsonSerializer.Serialize(usage.AdditionalCounts)
                : null));
    }

    public IReadOnlyList<AgentModelUsageSnapshot> DrainModelUsage()
    {
        var snapshots = new List<AgentModelUsageSnapshot>();
        while (modelUsage.TryDequeue(out var snapshot))
            snapshots.Add(snapshot);
        return snapshots;
    }
}
