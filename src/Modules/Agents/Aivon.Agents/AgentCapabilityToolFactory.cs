using System.ComponentModel;
using System.Text.Json;
using Aivon.Agents;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.Extensions.AI;

namespace Aivon.Agents.Runtime;

public sealed class AgentCapabilityToolFactory(
    CapabilityRegistry capabilityRegistry,
    ICapabilityExecutor capabilityExecutor,
    ITenantDbContextFactory tenantDbContextFactory,
    AgentDataProtector dataProtector,
    TimeProvider timeProvider)
{
    public IReadOnlyList<AITool> CreateTools(AgentDefinition definition, AgentRunRequest request)
    {
        var maxConcurrentTools = Math.Clamp(definition.ExecutionPolicy.MaxConcurrentTools, 1, 32);
        var maxToolCalls = Math.Clamp(definition.ExecutionPolicy.MaxToolCalls, 1, 1000);
        var gate = new SemaphoreSlim(maxConcurrentTools, maxConcurrentTools);
        var toolCallCount = 0;
        var tools = new List<AITool>();
        foreach (var binding in definition.CapabilityBindings)
        {
            if (!capabilityRegistry.TryGet(binding.CapabilityId, out var registration))
                continue;

            var descriptor = registration.Descriptor;
            if (!descriptor.IsEnabled ||
                descriptor.Kind != CapabilityKind.Query ||
                (descriptor.Exposure & CapabilityExposure.Agent) == 0 ||
                descriptor.RiskLevel != CapabilityRiskLevel.Low ||
                descriptor.RequiresApproval ||
                descriptor.ApprovalPolicy != ApprovalPolicyType.None)
                continue;

            var session = new AgentCapabilityToolSession(
                descriptor,
                binding,
                request,
                capabilityExecutor,
                tenantDbContextFactory,
                dataProtector,
                timeProvider,
                gate,
                () => Interlocked.Increment(ref toolCallCount),
                maxToolCalls);
            var functionName = ToToolName(descriptor.Id);
            var function = AIFunctionFactory.Create(
                (Func<JsonElement, CancellationToken, Task<string>>)session.InvokeAsync,
                new AIFunctionFactoryOptions
                {
                    Name = functionName,
                    Description = string.IsNullOrWhiteSpace(binding.Purpose)
                        ? descriptor.Description
                        : $"{descriptor.Description} {binding.Purpose}"
                });
            tools.Add(function);
        }

        return tools;
    }

    private static string ToToolName(string capabilityId)
    {
        var chars = capabilityId.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray();
        return new string(chars);
    }

    private sealed class AgentCapabilityToolSession(
        CapabilityDescriptor descriptor,
        AgentCapabilityBinding binding,
        AgentRunRequest request,
        ICapabilityExecutor capabilityExecutor,
        ITenantDbContextFactory tenantDbContextFactory,
        AgentDataProtector dataProtector,
        TimeProvider timeProvider,
        SemaphoreSlim gate,
        Func<int> incrementToolCallCount,
        int maxToolCalls)
    {
        [Description("Arguments for the capability, encoded as a JSON object.")]
        public async Task<string> InvokeAsync(
            JsonElement arguments,
            CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                if (incrementToolCallCount() > maxToolCalls)
                {
                    return JsonSerializer.Serialize(new
                    {
                        status = "Rejected",
                        errorCode = "AGENT_TOOL_CALL_LIMIT_REACHED"
                    });
                }

                var db = await tenantDbContextFactory.CreateAsync(
                    request.TenantId, cancellationToken);
                var now = timeProvider.GetUtcNow();
                var toolCallId = Guid.CreateVersion7();
                var inputJson = arguments.ValueKind == JsonValueKind.Undefined
                    ? "{}"
                    : arguments.GetRawText();
                var toolCall = new AIAgentToolCall
                {
                    TenantId = request.TenantId,
                    AgentRunId = request.AgentRunId,
                    ToolCallId = toolCallId.ToString("N"),
                    CapabilityId = descriptor.Id,
                    Status = AIAgentToolCallStatus.Running,
                    InputJson = dataProtector.Protect(
                        request.TenantId, "tool-input", toolCallId, inputJson),
                    StartedAt = now
                };
                db.AIAgentToolCalls.Add(toolCall);
                await AppendEventAsync(
                    db, "ToolStarted", toolCallId,
                    new { toolCallId, capabilityId = descriptor.Id }, now, cancellationToken);

                try
                {
                    var executionContext = request.ExecutionContext with
                    {
                        CallerContext = new CallerContext(
                            CapabilityCallerType.Agent,
                            AgentId: request.AgentId,
                            ToolId: descriptor.Id),
                        ConversationId = request.ConversationId,
                        AgentRunId = request.AgentRunId,
                        IdempotencyKey = toolCallId.ToString("N")
                    };
                    var invocation = new CapabilityInvocation(
                        descriptor.Id,
                        descriptor.Version,
                        arguments,
                        toolCallId.ToString("N"));
                    var result = await capabilityExecutor.ExecuteAsync(
                        invocation, executionContext, cancellationToken);

                    var resultJson = JsonSerializer.Serialize(new
                    {
                        status = result.Status.ToString(),
                        data = result.Data,
                        errors = result.Errors,
                        operationId = result.OperationId
                    });
                    toolCall.Status = result.Status == CapabilityResultStatus.Succeeded
                        ? AIAgentToolCallStatus.Succeeded
                        : AIAgentToolCallStatus.Failed;
                    toolCall.OperationId = result.OperationId;
                    toolCall.ResultJson = dataProtector.Protect(
                        request.TenantId, "tool-result", toolCallId, resultJson);
                    toolCall.CompletedAt = timeProvider.GetUtcNow();
                    if (result.Status != CapabilityResultStatus.Succeeded)
                    {
                        toolCall.ErrorCode = result.Errors.FirstOrDefault()?.Code ?? result.Status.ToString();
                        toolCall.ErrorMessage = result.Errors.FirstOrDefault()?.Message;
                    }
                    await AppendEventAsync(
                        db, "ToolCompleted", toolCallId,
                        new { toolCallId, capabilityId = descriptor.Id, status = result.Status.ToString() },
                        toolCall.CompletedAt.Value, cancellationToken);
                    return resultJson;
                }
                catch (Exception exception)
                {
                    toolCall.Status = AIAgentToolCallStatus.Failed;
                    toolCall.ErrorCode = "agent.tool.failed";
                    toolCall.ErrorMessage = exception.Message.Length > 2000
                        ? exception.Message[..2000]
                        : exception.Message;
                    toolCall.CompletedAt = timeProvider.GetUtcNow();
                    await db.SaveChangesAsync(cancellationToken);
                    throw;
                }
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task AppendEventAsync(
            TenantDbContext db,
            string eventType,
            Guid resourceId,
            object payload,
            DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            var run = await db.AIAgentRuns.SingleAsync(
                x => x.Id == request.AgentRunId, cancellationToken);
            run.LastEventSequence++;
            var eventId = Guid.CreateVersion7();
            var json = JsonSerializer.Serialize(payload);
            db.AIAgentRunEvents.Add(new AIAgentRunEvent
            {
                Id = eventId,
                TenantId = request.TenantId,
                AgentRunId = request.AgentRunId,
                Sequence = run.LastEventSequence,
                EventType = eventType,
                PayloadJson = dataProtector.Protect(
                    request.TenantId, "run-event", eventId, json),
                CreatedAt = occurredAt
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
