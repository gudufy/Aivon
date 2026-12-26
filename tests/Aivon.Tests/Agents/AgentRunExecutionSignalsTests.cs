using Aivon.Agents.Runtime;
using Microsoft.Extensions.AI;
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
    public void Model_usage_is_captured_as_individual_provider_responses()
    {
        var signals = new AgentRunExecutionSignals();
        signals.RecordModelUsage("model-a", new UsageDetails
        {
            InputTokenCount = 10,
            OutputTokenCount = 5,
            TotalTokenCount = 15,
            CachedInputTokenCount = 3
        });
        signals.RecordModelUsage("model-b", new UsageDetails
        {
            InputTokenCount = 20,
            OutputTokenCount = 7,
            TotalTokenCount = 27
        });

        var snapshots = signals.DrainModelUsage();

        Assert.Equal(2, snapshots.Count);
        Assert.Equal("model-a", snapshots[0].ProviderModelId);
        Assert.Equal(10, snapshots[0].InputTokenCount);
        Assert.Equal(5, snapshots[0].OutputTokenCount);
        Assert.Equal(3, snapshots[0].CachedInputTokenCount);
        Assert.Equal("model-b", snapshots[1].ProviderModelId);
        Assert.Equal(20, snapshots[1].InputTokenCount);
        Assert.Equal(7, snapshots[1].OutputTokenCount);
        Assert.Empty(signals.DrainModelUsage());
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
