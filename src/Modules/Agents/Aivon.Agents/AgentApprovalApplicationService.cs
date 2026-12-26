using System.Text.Json;
using Aivon.Agents;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

public sealed record AgentApprovalSummary(
    Guid Id,
    Guid AgentRunId,
    string CapabilityId,
    int ContractVersion,
    Guid InitiatorId,
    CapabilityApprovalStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);

public sealed record AgentApprovalDetail(
    Guid Id,
    Guid AgentRunId,
    string CapabilityId,
    int ContractVersion,
    Guid InitiatorId,
    JsonElement Parameters,
    string ParametersHash,
    CapabilityApprovalStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<AgentApprovalActionSummary> Actions);

public sealed record AgentApprovalActionSummary(
    string ActionType,
    Guid ActorId,
    string? Comment,
    DateTimeOffset OccurredAt);

/// <summary>
/// Coordinates human approval decisions with the approved Capability executor and
/// requeues the originating AgentRun only after the business operation is durable.
/// </summary>
public sealed class AgentApprovalApplicationService(
    ITenantDbContextFactory tenantDbContextFactory,
    ICapabilityApprovalService approvalService,
    ICapabilityAuthorizer authorizer,
    CapabilityRegistry capabilityRegistry,
    ICapabilityExecutor capabilityExecutor,
    AgentRunQueueService runQueue,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<AgentApprovalSummary>> ListPendingAsync(
        Guid tenantId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        EnsureContext(tenantId, context);
        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var requests = await db.CapabilityApprovalRequests.AsNoTracking()
            .Where(x => x.TenantId == tenantId &&
                        x.Status == CapabilityApprovalStatus.Pending &&
                        x.ExpiresAt > timeProvider.GetUtcNow())
            .OrderBy(x => x.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        var result = new List<AgentApprovalSummary>(requests.Count);
        foreach (var request in requests)
        {
            if (!await CanReviewAsync(request, context, cancellationToken))
                continue;
            if (request.AgentRunId is not Guid runId)
                continue;
            result.Add(ToSummary(request, runId));
        }
        return result;
    }

    public async Task<AgentApprovalDetail?> GetAsync(
        Guid tenantId,
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken = default)
    {
        EnsureContext(tenantId, context);
        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var request = await db.CapabilityApprovalRequests.AsNoTracking()
            .Include(x => x.Actions)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == approvalId, cancellationToken);
        if (request is null || request.AgentRunId is not Guid runId)
            return null;
        if (!await CanReviewAsync(request, context, cancellationToken))
            throw new UnauthorizedAccessException("The actor cannot review this approval request.");

        using var parameters = JsonDocument.Parse(request.ParametersSnapshot);
        return new AgentApprovalDetail(
            request.Id,
            runId,
            request.CapabilityId,
            request.ContractVersion,
            request.InitiatorId,
            parameters.RootElement.Clone(),
            request.ParametersHash,
            request.Status,
            request.CreatedAt,
            request.ExpiresAt,
            request.Actions.OrderBy(x => x.OccurredAt)
                .Select(x => new AgentApprovalActionSummary(
                    x.ActionType, x.ActorId, x.Comment, x.OccurredAt))
                .ToArray());
    }

    public async Task<AgentRunSummary> ApproveAndResumeAsync(
        Guid tenantId,
        Guid approvalId,
        CapabilityExecutionContext context,
        string? comment,
        CancellationToken cancellationToken = default)
    {
        EnsureContext(tenantId, context);
        var request = await LoadAgentApprovalAsync(tenantId, approvalId, context, cancellationToken);
        await approvalService.ApproveAsync(approvalId, comment, context, cancellationToken);

        var executionContext = context with
        {
            AgentRunId = request.AgentRunId,
            ConversationId = request.ConversationId,
            ApprovalId = approvalId,
            IdempotencyKey = request.IdempotencyKey
        };
        var result = await capabilityExecutor.ExecuteApprovedAsync(
            approvalId, executionContext, cancellationToken);
        if (result.Status != CapabilityResultStatus.Succeeded)
            throw new InvalidOperationException(
                $"The approval was recorded, but the capability operation did not complete: {result.Status}.");

        var toolResult = JsonSerializer.Serialize(new
        {
            status = result.Status.ToString(),
            data = result.Data,
            errors = result.Errors,
            operationId = result.OperationId,
            approvalId
        });
        return await runQueue.ResumeAfterApprovalAsync(
            tenantId,
            request.InitiatorId,
            request.AgentRunId!.Value,
            approvalId,
            context.Actor.UserId!.Value,
            $"The requested operation was approved and executed successfully. Capability result: {toolResult}",
            toolResult,
            approved: true,
            executionContext,
            cancellationToken);
    }

    public async Task<AgentRunSummary> RejectAndResumeAsync(
        Guid tenantId,
        Guid approvalId,
        CapabilityExecutionContext context,
        string? comment,
        CancellationToken cancellationToken = default)
    {
        EnsureContext(tenantId, context);
        var request = await LoadAgentApprovalAsync(tenantId, approvalId, context, cancellationToken);
        await approvalService.RejectAsync(approvalId, comment, context, cancellationToken);
        var executionContext = context with
        {
            AgentRunId = request.AgentRunId,
            ConversationId = request.ConversationId,
            ApprovalId = approvalId
        };
        var result = JsonSerializer.Serialize(new
        {
            status = "Rejected",
            approvalId,
            message = "The requested operation was rejected and was not executed."
        });
        return await runQueue.ResumeAfterApprovalAsync(
            tenantId,
            request.InitiatorId,
            request.AgentRunId!.Value,
            approvalId,
            context.Actor.UserId!.Value,
            $"The requested operation was rejected and was not executed. Approval result: {result} Continue without performing that operation.",
            result,
            approved: false,
            executionContext,
            cancellationToken);
    }

    private async Task<CapabilityApprovalRequest> LoadAgentApprovalAsync(
        Guid tenantId,
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var request = await db.CapabilityApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == approvalId, cancellationToken)
            ?? throw new KeyNotFoundException("Approval request was not found.");
        if (request.AgentRunId is not Guid runId)
            throw new InvalidOperationException("This approval request is not associated with an AgentRun.");
        var run = await db.AIAgentRuns.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == runId && x.InitiatorUserId == request.InitiatorId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The originating AgentRun was not found.");
        if (run.OrganizationId != context.OrganizationId)
            throw new UnauthorizedAccessException("Switch to the organization that owns this AgentRun.");
        if (run.Status is not (AIAgentRunStatus.WaitingForApproval or AIAgentRunStatus.Queued))
            throw new InvalidOperationException("The originating AgentRun is not awaiting or completing an approval.");
        return request;
    }

    private async Task<bool> CanReviewAsync(
        CapabilityApprovalRequest request,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (request.ExpiresAt <= timeProvider.GetUtcNow() ||
            (!request.AllowSelfApproval && request.InitiatorId == context.Actor.UserId))
            return false;
        if (!capabilityRegistry.TryGet(request.CapabilityId, out var capability) ||
            capability.Descriptor.Version != request.ContractVersion)
            return false;
        var approvalCapability = new CapabilityDescriptor(
            "capability.approval.approve",
            "Approve capability request",
            "Review and decide a pending capability request.",
            RequiredPermission: request.ApprovalPermission)
        {
            Kind = CapabilityKind.Command,
            Exposure = CapabilityExposure.UI
        };
        return await authorizer.AuthorizeAsync(approvalCapability, context, cancellationToken);
    }

    private static AgentApprovalSummary ToSummary(
        CapabilityApprovalRequest request,
        Guid runId) =>
        new(request.Id, runId, request.CapabilityId, request.ContractVersion,
            request.InitiatorId, request.Status, request.CreatedAt, request.ExpiresAt);

    private static void EnsureContext(Guid tenantId, CapabilityExecutionContext context)
    {
        if (tenantId == Guid.Empty || context.TenantId != tenantId ||
            !context.Actor.IsAuthenticated ||
            context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated tenant actor is required.");
    }
}
