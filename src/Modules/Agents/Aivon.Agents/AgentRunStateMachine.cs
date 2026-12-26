using Aivon.ControlPlane.Entities;

namespace Aivon.Agents.Runtime;

public sealed class AgentRunStateMachine
{
    private static readonly IReadOnlyDictionary<AIAgentRunStatus, HashSet<AIAgentRunStatus>> AllowedTransitions =
        new Dictionary<AIAgentRunStatus, HashSet<AIAgentRunStatus>>
        {
            [AIAgentRunStatus.Pending] = [AIAgentRunStatus.Queued, AIAgentRunStatus.Cancelled],
            [AIAgentRunStatus.Queued] = [AIAgentRunStatus.Running, AIAgentRunStatus.Cancelled, AIAgentRunStatus.Expired],
            [AIAgentRunStatus.Running] =
            [
                AIAgentRunStatus.WaitingForInput,
                AIAgentRunStatus.WaitingForApproval,
                AIAgentRunStatus.WaitingForExternalEvent,
                AIAgentRunStatus.Paused,
                AIAgentRunStatus.Succeeded,
                AIAgentRunStatus.Failed,
                AIAgentRunStatus.CancelRequested,
                AIAgentRunStatus.Expired,
                AIAgentRunStatus.RequiresIntervention
            ],
            [AIAgentRunStatus.WaitingForInput] =
                [AIAgentRunStatus.Running, AIAgentRunStatus.Cancelled, AIAgentRunStatus.Expired],
            [AIAgentRunStatus.WaitingForApproval] =
                [AIAgentRunStatus.Running, AIAgentRunStatus.Cancelled, AIAgentRunStatus.Expired],
            [AIAgentRunStatus.WaitingForExternalEvent] =
                [AIAgentRunStatus.Running, AIAgentRunStatus.Cancelled, AIAgentRunStatus.Expired],
            [AIAgentRunStatus.Paused] = [AIAgentRunStatus.Queued, AIAgentRunStatus.Cancelled],
            [AIAgentRunStatus.CancelRequested] =
                [AIAgentRunStatus.Cancelled, AIAgentRunStatus.Failed, AIAgentRunStatus.RequiresIntervention],
            [AIAgentRunStatus.RequiresIntervention] = [AIAgentRunStatus.Queued, AIAgentRunStatus.Cancelled]
        };

    public void Transition(
        AIAgentRun run,
        AIAgentRunStatus target,
        DateTimeOffset occurredAt,
        string? errorCode = null,
        string? errorMessage = null)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Status == target)
            return;

        if (!AllowedTransitions.TryGetValue(run.Status, out var allowed) || !allowed.Contains(target))
            throw new InvalidOperationException(
                $"Agent run state transition '{run.Status}' -> '{target}' is not allowed.");

        run.Status = target;
        run.LastHeartbeatAt = occurredAt;

        switch (target)
        {
            case AIAgentRunStatus.Queued:
                run.LeaseOwner = null;
                run.LeaseExpiresAt = null;
                run.CompletedAt = null;
                run.CancellationRequestedAt = null;
                run.ErrorCode = null;
                run.ErrorMessage = null;
                break;

            case AIAgentRunStatus.Running:
                run.StartedAt ??= occurredAt;
                run.CompletedAt = null;
                break;

            case AIAgentRunStatus.CancelRequested:
                run.CancellationRequestedAt ??= occurredAt;
                break;

            case AIAgentRunStatus.WaitingForInput:
            case AIAgentRunStatus.WaitingForApproval:
            case AIAgentRunStatus.WaitingForExternalEvent:
            case AIAgentRunStatus.Paused:
                run.LeaseOwner = null;
                run.LeaseExpiresAt = null;
                break;

            case AIAgentRunStatus.RequiresIntervention:
                run.LeaseOwner = null;
                run.LeaseExpiresAt = null;
                run.ErrorCode = errorCode;
                run.ErrorMessage = errorMessage;
                break;

            case AIAgentRunStatus.Succeeded:
            case AIAgentRunStatus.Failed:
            case AIAgentRunStatus.Cancelled:
            case AIAgentRunStatus.Expired:
                run.CompletedAt = occurredAt;
                run.LeaseOwner = null;
                run.LeaseExpiresAt = null;
                run.ErrorCode = errorCode;
                run.ErrorMessage = errorMessage;
                break;
        }
    }

    public static bool IsTerminal(AIAgentRunStatus status) =>
        status is AIAgentRunStatus.Succeeded or
            AIAgentRunStatus.Failed or
            AIAgentRunStatus.Cancelled or
            AIAgentRunStatus.Expired;
}
