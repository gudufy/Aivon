using Aivon.Agents.Runtime;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentRunExecutionSignalsTests
{
    [Fact]
    public void Approval_invocation_is_single_flight_and_publishes_pending_approval()
    {
        var signals = new AgentRunExecutionSignals();
        var approvalId = Guid.CreateVersion7();

        Assert.True(signals.TryBeginApprovalInvocation());
        Assert.False(signals.TryBeginApprovalInvocation());
        Assert.Null(signals.PendingApprovalId);

        signals.CompleteApprovalInvocation(approvalId, "Manager approval is required.");

        Assert.Equal(approvalId, signals.PendingApprovalId);
        Assert.Equal("Manager approval is required.", signals.PendingApprovalPrompt);
        Assert.False(signals.TryBeginApprovalInvocation());
    }

    [Fact]
    public void Failed_approval_invocation_releases_the_single_flight_slot()
    {
        var signals = new AgentRunExecutionSignals();

        Assert.True(signals.TryBeginApprovalInvocation());
        signals.CompleteApprovalInvocation(null, null);

        Assert.Null(signals.PendingApprovalId);
        Assert.True(signals.TryBeginApprovalInvocation());
        signals.CompleteApprovalInvocation(null, null);
    }
}
