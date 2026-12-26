namespace Aivon.Agents.Runtime;

/// <summary>
/// Carries a single approval suspension signal from an Agent capability tool to the
/// enclosing MAF runtime. The service is scoped to one worker execution.
/// </summary>
public sealed class AgentRunExecutionSignals
{
    private readonly object sync = new();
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
}
