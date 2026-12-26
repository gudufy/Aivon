using Aivon.Agents;
using Aivon.Agents.Runtime;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentExecutionBudgetTests
{
    [Fact]
    public void Model_calls_are_limited_per_run()
    {
        var budget = new AgentExecutionBudget(new AgentExecutionPolicy(
            MaxModelCalls: 1, MaxToolCalls: 10, MaxSteps: 10));

        budget.ConsumeModelCall();
        var exception = Assert.Throws<AgentExecutionBudgetExceededException>(
            budget.ConsumeModelCall);

        Assert.Equal("AGENT_MODEL_CALL_LIMIT_REACHED", exception.ErrorCode);
        Assert.Equal(2, budget.ModelCalls);
    }

    [Fact]
    public void Tool_calls_are_limited_per_run()
    {
        var budget = new AgentExecutionBudget(new AgentExecutionPolicy(
            MaxModelCalls: 10, MaxToolCalls: 1, MaxSteps: 10));

        Assert.True(budget.TryConsumeToolCall(out var firstError));
        Assert.Equal(string.Empty, firstError);
        Assert.False(budget.TryConsumeToolCall(out var secondError));
        Assert.Equal("AGENT_TOOL_CALL_LIMIT_REACHED", secondError);
    }

    [Fact]
    public void Combined_model_and_tool_steps_are_bounded()
    {
        var budget = new AgentExecutionBudget(new AgentExecutionPolicy(
            MaxModelCalls: 10, MaxToolCalls: 10, MaxSteps: 2));

        budget.ConsumeModelCall();
        Assert.True(budget.TryConsumeToolCall(out _));
        Assert.False(budget.TryConsumeToolCall(out var errorCode));

        Assert.Equal("AGENT_STEP_LIMIT_REACHED", errorCode);
        Assert.Equal(3, budget.Steps);
    }
}
