using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Aivon.ControlPlane.Capabilities;

public sealed class TenantCapabilityTransactionBehavior(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityTransactionBehavior
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask<ICapabilityTransactionScope> BeginAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        if (context.TenantId == Guid.Empty)
            throw new UnauthorizedAccessException("A trusted tenant context is required for a command transaction.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        try
        {
            CapabilityIdempotencyRecord? idempotencyRecord = null;
            string? inputHash = null;
            string? idempotencyKey = null;

            if (capability.RequiresIdempotencyKey)
            {
                idempotencyKey = context.IdempotencyKey?.Trim();
                if (string.IsNullOrWhiteSpace(idempotencyKey))
                    throw new ValidationException("An idempotency key is required.");
                if (idempotencyKey.Length > 200)
                    throw new ValidationException("Idempotency key cannot exceed 200 characters.");

                inputHash = ComputeInputHash(input);
                var existing = await FindIdempotencyRecordAsync(
                    db, context.TenantId, capability.Id, idempotencyKey, cancellationToken);
                if (existing is not null)
                    return CreateReplayOrThrow(db, existing, inputHash);

                idempotencyRecord = new CapabilityIdempotencyRecord
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = context.TenantId,
                    CapabilityId = capability.Id,
                    IdempotencyKey = idempotencyKey,
                    InputHash = inputHash,
                    Status = CapabilityIdempotencyStatus.Running,
                    ResultJson = "null",
                    ResultType = "null",
                    OperationId = operationId,
                    StartedAt = timeProvider.GetUtcNow()
                };
            }

            var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            if (idempotencyRecord is not null)
            {
                db.CapabilityIdempotencyRecords.Add(idempotencyRecord);
                try
                {
                    // Reserve the key inside the same transaction as the business operation.
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    await transaction.DisposeAsync();
                    db.Entry(idempotencyRecord).State = EntityState.Detached;

                    var existing = await FindIdempotencyRecordAsync(
                        db, context.TenantId, capability.Id, idempotencyKey!, CancellationToken.None);
                    if (existing is not null)
                        return CreateReplayOrThrow(db, existing, inputHash!);
                    throw;
                }
            }

            return new TenantCapabilityTransactionScope(
                db, transaction, capability, input, context, operationId,
                timeProvider.GetUtcNow(), timeProvider, idempotencyRecord);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private static async Task<CapabilityIdempotencyRecord?> FindIdempotencyRecordAsync(
        TenantDbContext db,
        Guid tenantId,
        string capabilityId,
        string key,
        CancellationToken cancellationToken) =>
        await db.CapabilityIdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(x =>
            x.TenantId == tenantId && x.CapabilityId == capabilityId && x.IdempotencyKey == key,
            cancellationToken);

    private static ICapabilityTransactionScope CreateReplayOrThrow(
        TenantDbContext db,
        CapabilityIdempotencyRecord record,
        string inputHash)
    {
        if (!string.Equals(record.InputHash, inputHash, StringComparison.Ordinal))
            throw new CapabilityIdempotencyConflictException(
                "The idempotency key was already used with different input.");
        if (record.Status != CapabilityIdempotencyStatus.Completed || record.CompletedAt is null)
            throw new CapabilityIdempotencyConflictException(
                "A request with this idempotency key is already in progress.");
        return new ReplayScope(db, record.ResultJson, record.OperationId);
    }

    private static string ComputeInputHash(object input) =>
        Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(input, input.GetType(), JsonOptions)));

    private sealed class ReplayScope(TenantDbContext db, string resultJson, Guid operationId) : ICapabilityTransactionScope
    {
        public bool IsReplay => true;
        public Guid? ReplayOperationId => operationId;

        public object? GetReplayResult(Type resultType) =>
            JsonSerializer.Deserialize(resultJson, resultType, JsonOptions);

        public Task CommitAsync(object? result, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("An idempotency replay cannot be committed again.");

        public ValueTask DisposeAsync() => db.DisposeAsync();
    }

    private sealed class TenantCapabilityTransactionScope(
        TenantDbContext db,
        IDbContextTransaction transaction,
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        DateTimeOffset startedAt,
        TimeProvider timeProvider,
        CapabilityIdempotencyRecord? idempotencyRecord) : ICapabilityTransactionScope
    {
        private bool _committed;
        public bool IsReplay => false;
        public Guid? ReplayOperationId => null;

        public object? GetReplayResult(Type resultType) =>
            throw new InvalidOperationException("This capability execution is not an idempotency replay.");

        public async Task CommitAsync(object? result, CancellationToken cancellationToken)
        {
            if (_committed)
                throw new InvalidOperationException("Capability transaction has already been committed.");

            var completedAt = timeProvider.GetUtcNow();
            var actorId = context.Actor.UserId ?? context.ActorId;
            var resultType = result?.GetType().FullName ?? "null";
            var callerId = context.CallerContext.ClientId ??
                           context.CallerContext.AgentId ??
                           context.CallerContext.ToolId;

            if (idempotencyRecord is not null)
            {
                idempotencyRecord.Status = CapabilityIdempotencyStatus.Completed;
                idempotencyRecord.ResultJson = JsonSerializer.Serialize(
                    result, result?.GetType() ?? typeof(object), JsonOptions);
                idempotencyRecord.ResultType = resultType;
                idempotencyRecord.CompletedAt = completedAt;
            }

            db.CapabilityAudits.Add(new CapabilityAuditRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = context.TenantId,
                CapabilityId = capability.Id,
                ContractVersion = capability.Version,
                ActorId = actorId,
                CallerType = context.CallerContext.Type.ToString(),
                CallerId = callerId,
                CorrelationId = context.CorrelationId,
                OperationId = operationId,
                InputType = input.GetType().FullName ?? input.GetType().Name,
                InputHash = ComputeInputHash(input),
                ResultType = resultType,
                ResultStatus = "Succeeded",
                StartedAt = startedAt,
                CompletedAt = completedAt
            });

            var eventId = Guid.CreateVersion7();
            var payload = JsonSerializer.Serialize(new
            {
                EventId = eventId,
                TenantId = context.TenantId,
                OperationId = operationId,
                CapabilityId = capability.Id,
                CapabilityVersion = capability.Version,
                ActorId = actorId,
                CallerType = context.CallerContext.Type.ToString(),
                CorrelationId = context.CorrelationId,
                OccurredAt = completedAt,
                ResultType = resultType
            }, JsonOptions);

            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = eventId,
                TenantId = context.TenantId,
                EventType = "Aivon.Capability.Executed.v1",
                PayloadJson = payload,
                OccurredAt = completedAt
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _committed = true;
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (!_committed)
                {
                    try { await transaction.RollbackAsync(CancellationToken.None); }
                    catch { /* Preserve the original execution failure. */ }
                }
            }
            finally
            {
                try
                {
                    await transaction.DisposeAsync();
                }
                finally
                {
                    await db.DisposeAsync();
                }
            }
        }
    }
}
