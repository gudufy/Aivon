using Aivon.Agents;

namespace Aivon.Agents.Runtime;

public sealed class AgentExecutionBudgetExceededException(string errorCode)
    : InvalidOperationException(errorCode)
{
    public string ErrorCode { get; } = errorCode;
}

public sealed class AgentExecutionBudget
{
    private readonly int _maxModelCalls;
    private readonly int _maxToolCalls;
    private readonly int _maxSteps;
    private int _modelCalls;
    private int _toolCalls;
    private int _steps;

    public AgentExecutionBudget(
        AgentExecutionPolicy policy,
        int initialModelCalls = 0,
        int initialSteps = 0)
    {
        ArgumentNullException.ThrowIfNull(policy);
        _maxModelCalls = Math.Clamp(policy.MaxModelCalls, 1, 1000);
        _maxToolCalls = Math.Clamp(policy.MaxToolCalls, 1, 1000);
        _maxSteps = Math.Clamp(policy.MaxSteps, 1, 2000);
        if (initialModelCalls < 0 || initialSteps < 0 ||
            initialModelCalls > _maxModelCalls || initialSteps > _maxSteps)
            throw new ArgumentOutOfRangeException(nameof(initialModelCalls),
                "Previously consumed Agent budget is outside the configured limits.");
        _modelCalls = initialModelCalls;
        _steps = initialSteps;
    }

    public int ModelCalls => Volatile.Read(ref _modelCalls);
    public int ToolCalls => Volatile.Read(ref _toolCalls);
    public int Steps => Volatile.Read(ref _steps);

    public void ConsumeModelCall()
    {
        if (Interlocked.Increment(ref _modelCalls) > _maxModelCalls)
            throw new AgentExecutionBudgetExceededException("AGENT_MODEL_CALL_LIMIT_REACHED");
        if (Interlocked.Increment(ref _steps) > _maxSteps)
            throw new AgentExecutionBudgetExceededException("AGENT_STEP_LIMIT_REACHED");
    }

    public bool TryConsumeToolCall(out string errorCode)
    {
        if (Interlocked.Increment(ref _steps) > _maxSteps)
        {
            errorCode = "AGENT_STEP_LIMIT_REACHED";
            return false;
        }

        if (Interlocked.Increment(ref _toolCalls) > _maxToolCalls)
        {
            errorCode = "AGENT_TOOL_CALL_LIMIT_REACHED";
            return false;
        }

        errorCode = string.Empty;
        return true;
    }
}
