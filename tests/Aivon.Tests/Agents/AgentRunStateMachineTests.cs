using Aivon.Agents.Runtime;
using Aivon.ControlPlane.Entities;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentRunStateMachineTests
{
    [Fact]
    public void State_machine_allows_only_documented_run_lifecycle()
    {
        var machine = new AgentRunStateMachine();
        var now = DateTimeOffset.UtcNow;
        var run = NewRun();

        machine.Transition(run, AIAgentRunStatus.Queued, now);
        machine.Transition(run, AIAgentRunStatus.Running, now.AddSeconds(1));
        machine.Transition(run, AIAgentRunStatus.WaitingForApproval, now.AddSeconds(2));
        machine.Transition(run, AIAgentRunStatus.Running, now.AddSeconds(3));
        machine.Transition(run, AIAgentRunStatus.Succeeded, now.AddSeconds(4));

        Assert.Equal(AIAgentRunStatus.Succeeded, run.Status);
        Assert.Equal(now.AddSeconds(1), run.StartedAt);
        Assert.Equal(now.AddSeconds(4), run.CompletedAt);
        Assert.True(AgentRunStateMachine.IsTerminal(run.Status));
    }

    [Theory]
    [InlineData(AIAgentRunStatus.WaitingForInput)]
    [InlineData(AIAgentRunStatus.WaitingForApproval)]
    [InlineData(AIAgentRunStatus.WaitingForExternalEvent)]
    public void Waiting_run_can_return_to_durable_queue(AIAgentRunStatus waitingStatus)
    {
        var machine = new AgentRunStateMachine();
        var now = DateTimeOffset.UtcNow;
        var run = NewRun();
        machine.Transition(run, AIAgentRunStatus.Queued, now);
        machine.Transition(run, AIAgentRunStatus.Running, now.AddSeconds(1));
        machine.Transition(run, waitingStatus, now.AddSeconds(2));

        machine.Transition(run, AIAgentRunStatus.Queued, now.AddSeconds(3));

        Assert.Equal(AIAgentRunStatus.Queued, run.Status);
        Assert.Null(run.CompletedAt);
    }

    [Fact]
    public void State_machine_rejects_skipping_required_states()
    {
        var machine = new AgentRunStateMachine();
        var run = NewRun();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            machine.Transition(run, AIAgentRunStatus.Succeeded, DateTimeOffset.UtcNow));

        Assert.Contains("Pending' -> 'Succeeded", exception.Message);
    }

    [Fact]
    public void Requires_intervention_can_be_requeued_but_terminal_runs_cannot()
    {
        var machine = new AgentRunStateMachine();
        var now = DateTimeOffset.UtcNow;
        var run = NewRun();
        machine.Transition(run, AIAgentRunStatus.Queued, now);
        machine.Transition(run, AIAgentRunStatus.Running, now);
        machine.Transition(run, AIAgentRunStatus.RequiresIntervention, now);
        Assert.False(AgentRunStateMachine.IsTerminal(run.Status));

        machine.Transition(run, AIAgentRunStatus.Queued, now.AddSeconds(1));
        machine.Transition(run, AIAgentRunStatus.Running, now.AddSeconds(2));
        machine.Transition(run, AIAgentRunStatus.Failed, now.AddSeconds(3), "test.failed");

        Assert.True(AgentRunStateMachine.IsTerminal(run.Status));
        Assert.Throws<InvalidOperationException>(() =>
            machine.Transition(run, AIAgentRunStatus.Queued, now.AddSeconds(4)));
    }

    [Fact]
    public void Cancel_request_can_only_finish_as_cancelled_failed_or_intervention()
    {
        var machine = new AgentRunStateMachine();
        var now = DateTimeOffset.UtcNow;
        var run = NewRun();
        machine.Transition(run, AIAgentRunStatus.Queued, now);
        machine.Transition(run, AIAgentRunStatus.Running, now);
        machine.Transition(run, AIAgentRunStatus.CancelRequested, now.AddSeconds(1));

        Assert.NotNull(run.CancellationRequestedAt);
        Assert.Throws<InvalidOperationException>(() =>
            machine.Transition(run, AIAgentRunStatus.Succeeded, now.AddSeconds(2)));

        machine.Transition(run, AIAgentRunStatus.Cancelled, now.AddSeconds(2), "agent.run.cancelled");
        Assert.Equal(AIAgentRunStatus.Cancelled, run.Status);
    }

    private static AIAgentRun NewRun() =>
        new()
        {
            TenantId = Guid.CreateVersion7(),
            ConversationId = Guid.CreateVersion7(),
            TurnId = Guid.CreateVersion7(),
            AgentId = "test-agent",
            AgentVersion = "1.0",
            ModelKey = "default",
            InitiatorUserId = Guid.CreateVersion7(),
            CreatedAt = DateTimeOffset.UtcNow
        };
}
