using System.ComponentModel;
using System.Text.Json;
using Aivon.Agents;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.Extensions.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.Agents.Runtime;

public sealed class AgentCapabilityToolFactory(
    CapabilityRegistry capabilityRegistry,
    ICapabilityExecutor capabilityExecutor,
    IServiceScopeFactory scopeFactory,
    AgentDataProtector dataProtector,
    TimeProvider timeProvider,
    AgentRunExecutionSignals? executionSignals = null)
{
    public IReadOnlyList<AITool> CreateTools(AgentDefinition definition, AgentRunRequest request, AgentExecutionBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var hasApprovalCapableTool = definition.CapabilityBindings.Any(binding =>
            capabilityRegistry.TryGet(binding.CapabilityId, out var registration) &&
            (registration.Descriptor.RequiresApproval ||
             registration.Descriptor.ApprovalPolicy != ApprovalPolicyType.None));
        // Serialize tool execution whenever approval can suspend the run. This ensures
        // queued tools observe the pending approval signal before invoking side effects.
        var maxConcurrentTools = hasApprovalCapableTool
            ? 1
            : Math.Clamp(definition.ExecutionPolicy.MaxConcurrentTools, 1, 32);
        var gate = new SemaphoreSlim(maxConcurrentTools, maxConcurrentTools);
        var tools = new List<AITool>();
        foreach (var binding in definition.CapabilityBindings)
        {
            if (!capabilityRegistry.TryGet(binding.CapabilityId, out var registration))
                continue;

            var descriptor = registration.Descriptor;
            var isReadOnlyQuery = descriptor.Kind == CapabilityKind.Query;
            var isIdempotentCommand = descriptor.Kind == CapabilityKind.Command &&
                                      descriptor.RequiresIdempotencyKey;
            var isApprovalCapable =
                descriptor.RequiresApproval || descriptor.ApprovalPolicy != ApprovalPolicyType.None;
            if (!descriptor.IsEnabled ||
                (!isReadOnlyQuery && !isIdempotentCommand) ||
                (descriptor.Exposure & CapabilityExposure.Agent) == 0 ||
                descriptor.RiskLevel != CapabilityRiskLevel.Low ||
                (isApprovalCapable && (!isIdempotentCommand || executionSignals is null)))
                continue;

            var session = new AgentCapabilityToolSession(
                descriptor,
                request,
                capabilityExecutor,
                scopeFactory,
                dataProtector,
                timeProvider,
                gate,
                budget,
                executionSignals,
                isApprovalCapable);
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
        AgentRunRequest request,
        ICapabilityExecutor capabilityExecutor,
        IServiceScopeFactory scopeFactory,
        AgentDataProtector dataProtector,
        TimeProvider timeProvider,
        SemaphoreSlim gate,
        AgentExecutionBudget budget,
        AgentRunExecutionSignals? executionSignals,
        bool isApprovalCapable)
    {
        [Description("Arguments for the capability, encoded as a JSON object.")]
        public async Task<string> InvokeAsync(
            JsonElement arguments,
            CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);
            var approvalInvocationAcquired = false;
            var approvalInvocationCompleted = false;
            try
            {
                if (!budget.TryConsumeToolCall(out var budgetErrorCode))
                {
                    return JsonSerializer.Serialize(new
                    {
                        status = "Rejected",
                        errorCode = budgetErrorCode
                    });
                }

                if (executionSignals?.PendingApprovalId is not null)
                {
                    return JsonSerializer.Serialize(new
                    {
                        status = "Rejected",
                        errorCode = "agent.approval.already_pending",
                        message = "The AgentRun is suspended while an approval request is pending."
                    });
                }

                // Tool-call persistence must not share the capability executor's scoped
                // DbContext. Command transaction cleanup intentionally clears its tracker.
                await using var persistenceScope = scopeFactory.CreateAsyncScope();
                var persistenceFactory = persistenceScope.ServiceProvider
                    .GetRequiredService<ITenantDbContextFactory>();
                var db = await persistenceFactory.CreateAsync(
                    request.TenantId, cancellationToken);
                var now = timeProvider.GetUtcNow();
                if (request.LeaseOwner is not null)
                {
                    var leaseIsCurrent = await db.AIAgentRunLocks.AsNoTracking().AnyAsync(x =>
                        x.AgentRunId == request.AgentRunId &&
                        x.LeaseOwner == request.LeaseOwner &&
                        x.Generation == request.LeaseGeneration &&
                        x.LeaseExpiresAt > now &&
                        db.AIAgentRuns.Any(run =>
                            run.Id == request.AgentRunId &&
                            run.Status == AIAgentRunStatus.Running &&
                            run.CancellationRequestedAt == null), cancellationToken);
                    if (!leaseIsCurrent)
                        return JsonSerializer.Serialize(new
                        {
                            status = "Rejected",
                            errorCode = "agent.run.lease_lost"
                        });
                }
                if (isApprovalCapable && executionSignals is not null)
                {
                    if (!executionSignals.TryBeginApprovalInvocation())
                    {
                        return JsonSerializer.Serialize(new
                        {
                            status = "Rejected",
                            errorCode = "agent.approval.already_pending",
                            message = "Another approval request is already pending for this AgentRun."
                        });
                    }
                    approvalInvocationAcquired = true;
                }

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
                        operationId = result.OperationId,
                        approvalId = result.ApprovalId
                    });
                    toolCall.Status = result.Status switch
                    {
                        CapabilityResultStatus.Succeeded => AIAgentToolCallStatus.Succeeded,
                        CapabilityResultStatus.PendingApproval => AIAgentToolCallStatus.PendingApproval,
                        _ => AIAgentToolCallStatus.Failed
                    };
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
                        db,
                        result.Status == CapabilityResultStatus.PendingApproval
                            ? "ToolApprovalRequested"
                            : "ToolCompleted",
                        toolCallId,
                        new
                        {
                            toolCallId,
                            capabilityId = descriptor.Id,
                            status = result.Status.ToString(),
                            approvalId = result.ApprovalId
                        },
                        toolCall.CompletedAt.Value,
                        cancellationToken);
                    if (result.Status == CapabilityResultStatus.PendingApproval)
                    {
                        if (result.ApprovalId is not Guid approvalId || approvalId == Guid.Empty)
                            throw new InvalidOperationException(
                                "The capability executor returned PendingApproval without an approval identifier.");
                        executionSignals?.CompleteApprovalInvocation(
                            approvalId, "This action requires approval before it can continue.");
                        approvalInvocationCompleted = true;
                    }
                    return resultJson;
                }
                catch (Exception)
                {
                    // The capability may have performed an external side effect before
                    // cancellation or transport failure surfaced. Keep the ToolCall in
                    // Running (unknown outcome) so recovery cannot mistake it for safe
                    // to replay. The initial Running row was persisted with ToolStarted.
                    toolCall.ErrorCode = "agent.tool.outcome-unknown";
                    toolCall.ErrorMessage =
                        "The capability invocation ended without a confirmed outcome. Reconcile before retrying.";
                    try
                    {
                        await AppendEventAsync(
                            db, "ToolOutcomeUnknown", toolCallId,
                            new
                            {
                                toolCallId,
                                capabilityId = descriptor.Id,
                                status = "OutcomeUnknown"
                            },
                            timeProvider.GetUtcNow(),
                            CancellationToken.None);
                    }
                    catch
                    {
                        // Preserve the original invocation exception. The durable
                        // Running ToolCall row still marks this operation for review.
                    }
                    throw;
                }
            }
            finally
            {
                if (approvalInvocationAcquired && executionSignals is not null && !approvalInvocationCompleted)
                {
                    try
                    {
                        executionSignals!.CompleteApprovalInvocation(null, null);
                    }
                    catch (InvalidOperationException)
                    {
                        // The invocation may have failed before acquiring the approval slot.
                    }
                }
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
