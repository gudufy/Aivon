using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Capabilities;

internal sealed class TenantCapabilityApprovalService(
    ITenantDbContextFactory tenantDbContextFactory,
    ICapabilityAuthorizer authorizer,
    CapabilityRegistry registry,
    TimeProvider timeProvider) : ICapabilityApprovalService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask<CapabilityApprovalRequestResult> CreateRequestAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        EnsureActor(context);
        if (context.TenantId == Guid.Empty)
            throw new UnauthorizedAccessException("A tenant context is required to create an approval request.");
        if (capability.ApprovalExpiresAfter <= TimeSpan.Zero ||
            capability.ApprovalExpiresAfter > TimeSpan.FromDays(7))
            throw new InvalidOperationException("Approval expiration must be between zero and seven days.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var existing = await db.CapabilityApprovalRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TenantId == context.TenantId && x.OperationId == operationId, cancellationToken);
        if (existing is not null)
            return new CapabilityApprovalRequestResult(existing.Id, existing.ExpiresAt);

        var now = timeProvider.GetUtcNow();
        var snapshot = JsonSerializer.Serialize(input, input.GetType(), JsonOptions);
        var request = new CapabilityApprovalRequest
        {
            Id = Guid.CreateVersion7(),
            TenantId = context.TenantId,
            CapabilityId = capability.Id,
            ContractVersion = capability.Version,
            InitiatorId = context.Actor.UserId!.Value,
            AgentRunId = context.AgentRunId,
            ConversationId = context.ConversationId,
            OperationId = operationId,
            ParametersSnapshot = snapshot,
            ParametersHash = Hash(snapshot),
            IdempotencyKey = context.IdempotencyKey,
            ApprovalPermission = capability.ApprovalPermission,
            AllowSelfApproval = capability.AllowSelfApproval,
            Status = CapabilityApprovalStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now.Add(capability.ApprovalExpiresAfter)
        };

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.CapabilityApprovalRequests.Add(request);
        db.CapabilityApprovalActions.Add(NewAction(
            request, "Created", request.InitiatorId, "Approval request created.", now));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new CapabilityApprovalRequestResult(request.Id, request.ExpiresAt);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.Entry(request).State = EntityState.Detached;
            var raced = await db.CapabilityApprovalRequests.AsNoTracking()
                .SingleOrDefaultAsync(x => x.TenantId == context.TenantId && x.OperationId == operationId,
                    CancellationToken.None);
            if (raced is not null)
                return new CapabilityApprovalRequestResult(raced.Id, raced.ExpiresAt);
            throw;
        }
    }

    public async ValueTask<CapabilityApprovalSnapshot> GetApprovedSnapshotAsync(
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        EnsureActor(context);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var request = await db.CapabilityApprovalRequests.SingleOrDefaultAsync(
            x => x.TenantId == context.TenantId && x.Id == approvalId, cancellationToken)
            ?? throw new KeyNotFoundException("Approval request was not found.");

        await ExpireIfNeededAsync(db, request, cancellationToken);
        if (request.Status != CapabilityApprovalStatus.Approved)
            throw new InvalidOperationException("Approval request is not approved or has already been used.");

        var hash = Hash(request.ParametersSnapshot);
        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(hash), Convert.FromHexString(request.ParametersHash)))
            throw new InvalidOperationException("The approved parameter snapshot failed integrity validation.");

        return new CapabilityApprovalSnapshot(
            request.Id,
            request.CapabilityId,
            request.ContractVersion,
            request.ParametersSnapshot,
            request.ParametersHash,
            request.OperationId,
            request.InitiatorId,
            request.IdempotencyKey);
    }

    public async ValueTask ApproveAsync(
        Guid approvalId,
        string? comment,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var request = await GetPendingRequestAsync(approvalId, context, cancellationToken);
        await AuthorizeApproverAsync(request, context, cancellationToken);
        var actorId = context.Actor.UserId!.Value;
        request.Status = CapabilityApprovalStatus.Approved;
        request.ApproverId = actorId;
        request.ApprovedAt = timeProvider.GetUtcNow();
        request.Actions.Add(NewAction(request, "Approved", actorId, comment, request.ApprovedAt.Value));
        await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        // The scoped factory returns the same context used to load the request.
        await requestContext(context).SaveChangesAsync(cancellationToken);

        TenantDbContext requestContext(CapabilityExecutionContext _) =>
            _cachedContext ?? throw new InvalidOperationException("Approval context is unavailable.");
    }

    public async ValueTask RejectAsync(
        Guid approvalId,
        string? comment,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var request = await GetRequestAsync(db, approvalId, context.TenantId, cancellationToken);
        await ExpireIfNeededAsync(db, request, cancellationToken);
        if (request.Status != CapabilityApprovalStatus.Pending)
            throw new InvalidOperationException("Only a pending approval can be rejected.");
        await AuthorizeApproverAsync(request, context, cancellationToken);
        var actorId = context.Actor.UserId!.Value;
        request.Status = CapabilityApprovalStatus.Rejected;
        request.ApproverId = actorId;
        db.CapabilityApprovalActions.Add(NewAction(request, "Rejected", actorId, comment, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async ValueTask CancelAsync(
        Guid approvalId,
        string? comment,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        EnsureActor(context);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var request = await GetRequestAsync(db, approvalId, context.TenantId, cancellationToken);
        if (request.InitiatorId != context.Actor.UserId)
            throw new UnauthorizedAccessException("Only the approval initiator can cancel this request.");
        if (request.Status is not (CapabilityApprovalStatus.Pending or CapabilityApprovalStatus.Approved))
            throw new InvalidOperationException("This approval request can no longer be cancelled.");

        request.Status = CapabilityApprovalStatus.Cancelled;
        db.CapabilityApprovalActions.Add(NewAction(
            request, "Cancelled", context.Actor.UserId!.Value, comment, timeProvider.GetUtcNow()));
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<CapabilityApprovalRequest> GetPendingRequestAsync(
        Guid approvalId,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        EnsureActor(context);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var request = await GetRequestAsync(db, approvalId, context.TenantId, cancellationToken);
        await ExpireIfNeededAsync(db, request, cancellationToken);
        if (request.Status != CapabilityApprovalStatus.Pending)
            throw new InvalidOperationException("Only a pending approval can be actioned.");
        return request;
    }

    private async Task<CapabilityApprovalRequest> GetRequestAsync(
        TenantDbContext db,
        Guid approvalId,
        Guid tenantId,
        CancellationToken cancellationToken) =>
        await db.CapabilityApprovalRequests
            .Include(x => x.Actions)
            .SingleOrDefaultAsync(x => x.TenantId == tenantId && x.Id == approvalId, cancellationToken)
        ?? throw new KeyNotFoundException("Approval request was not found.");

    private async Task ExpireIfNeededAsync(
        TenantDbContext db,
        CapabilityApprovalRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Status == CapabilityApprovalStatus.Pending && request.ExpiresAt <= timeProvider.GetUtcNow())
        {
            request.Status = CapabilityApprovalStatus.Expired;
            db.CapabilityApprovalActions.Add(NewAction(
                request, "Expired", Guid.Empty, "Approval request expired.", timeProvider.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
            throw new InvalidOperationException("Approval request has expired.");
        }
    }

    private async Task AuthorizeApproverAsync(
        CapabilityApprovalRequest request,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        EnsureActor(context);
        var actorId = context.Actor.UserId!.Value;
        if (!request.AllowSelfApproval && request.InitiatorId == actorId)
            throw new UnauthorizedAccessException("Self-approval is not permitted for this capability.");

        var approvalCapability = new CapabilityDescriptor(
            "capability.approval.approve",
            "Approve capability request",
            "Approve or reject a pending capability request.",
            RequiredPermission: request.ApprovalPermission)
        {
            Kind = CapabilityKind.Command,
            Exposure = CapabilityExposure.All,
            RequiresTenant = true,
            RequiresAuthenticatedActor = true
        };

        if (!await authorizer.AuthorizeAsync(approvalCapability, context, cancellationToken))
            throw new UnauthorizedAccessException("The actor does not have permission to approve capability requests.");

        if (!registry.TryGet(request.CapabilityId, out var capability) ||
            capability.Descriptor.Version != request.ContractVersion)
            throw new InvalidOperationException("The capability definition changed after the approval request was created.");
    }

    private static void EnsureActor(CapabilityExecutionContext context)
    {
        if (context.TenantId == Guid.Empty || !context.Actor.IsAuthenticated ||
            context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated tenant member is required.");
    }

    private static CapabilityApprovalAction NewAction(
        CapabilityApprovalRequest request,
        string action,
        Guid actorId,
        string? comment,
        DateTimeOffset occurredAt) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = request.TenantId,
            ApprovalId = request.Id,
            ActionType = action,
            ActorId = actorId,
            Comment = comment,
            OccurredAt = occurredAt
        };

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
