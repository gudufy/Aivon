using System.Security.Cryptography;
using System.Text.Json;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore.Storage;
namespace Aivon.ControlPlane.Capabilities;
public sealed class TenantCapabilityTransactionBehavior(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityTransactionBehavior
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public async ValueTask<ICapabilityTransactionScope> BeginAsync(
        CapabilityDescriptor capability, object input, CapabilityExecutionContext context,
        Guid operationId, CancellationToken cancellationToken)
    {
        if (context.TenantId == Guid.Empty) throw new UnauthorizedAccessException("A trusted tenant context is required for a command transaction.");
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        return new Scope(db, transaction, capability, input, context, operationId, timeProvider.GetUtcNow(), timeProvider);
    }

    private sealed class Scope(
        TenantDbContext db, IDbContextTransaction transaction, CapabilityDescriptor capability,
        object input, CapabilityExecutionContext context, Guid operationId,
        DateTimeOffset startedAt, TimeProvider timeProvider) : ICapabilityTransactionScope
    {
        private bool _committed;
        public async Task CommitAsync(object? result, CancellationToken cancellationToken)
        {
            if (_committed) throw new InvalidOperationException("Capability transaction has already been committed.");
            var completedAt = timeProvider.GetUtcNow();
            var inputHash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input, input.GetType(), JsonOptions)));
            var actorId = context.Actor.UserId ?? context.ActorId;
            var resultType = result?.GetType().FullName ?? "null";
            var callerId = context.CallerContext.ClientId ?? context.CallerContext.AgentId ?? context.CallerContext.ToolId;
            db.CapabilityAudits.Add(new CapabilityAuditRecord
            {
                Id = Guid.CreateVersion7(), TenantId = context.TenantId, CapabilityId = capability.Id,
                ContractVersion = capability.Version, ActorId = actorId,
                CallerType = context.CallerContext.Type.ToString(), CallerId = callerId,
                CorrelationId = context.CorrelationId, OperationId = operationId,
                InputType = input.GetType().FullName ?? input.GetType().Name, InputHash = inputHash,
                ResultType = resultType, ResultStatus = "Succeeded", StartedAt = startedAt, CompletedAt = completedAt
            });
            var payload = JsonSerializer.Serialize(new
            {
                EventId = Guid.CreateVersion7(), TenantId = context.TenantId, OperationId = operationId,
                CapabilityId = capability.Id, CapabilityVersion = capability.Version, ActorId = actorId,
                CallerType = context.CallerContext.Type.ToString(), CorrelationId = context.CorrelationId,
                OccurredAt = completedAt, ResultType = resultType
            }, JsonOptions);
            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = Guid.CreateVersion7(), TenantId = context.TenantId,
                EventType = "Aivon.Capability.Executed.v1", PayloadJson = payload, OccurredAt = completedAt
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _committed = true;
        }
        public async ValueTask DisposeAsync()
        {
            if (!_committed) { try { await transaction.RollbackAsync(CancellationToken.None); } catch { } }
            await transaction.DisposeAsync();
        }
    }
}
