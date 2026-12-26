using System.Text.Json;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

public sealed record AgentRunLease(
    Guid TenantId,
    Guid RunId,
    string WorkerId,
    long Generation,
    DateTimeOffset ExpiresAt);

/// <summary>
/// Owns database-backed AgentRun leases in a separate table so heartbeats do not
/// update the AgentRun rowversion while the execution scope is persisting run events.
/// </summary>
public sealed class AgentRunLeaseManager(
    ITenantDbContextFactory tenantDbContextFactory,
    AgentRunStateMachine stateMachine,
    AgentDataProtector dataProtector)
{
    public async Task<AgentRunLease?> ClaimNextAsync(
        Guid tenantId,
        string workerId,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        Validate(tenantId, workerId, leaseDuration);
        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;

            var run = await db.AIAgentRuns
                .Where(x => x.Status == AIAgentRunStatus.Queued &&
                            (x.NextAttemptAt == null || x.NextAttemptAt <= now) &&
                            !db.AIAgentRunLocks.Any(runLock =>
                                runLock.AgentRunId == x.Id &&
                                runLock.LeaseOwner != null &&
                                runLock.LeaseExpiresAt > now))
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (run is null)
                return null;

            var runLock = await db.AIAgentRunLocks.SingleOrDefaultAsync(
                x => x.AgentRunId == run.Id, cancellationToken);
            if (runLock is not null &&
                !string.IsNullOrWhiteSpace(runLock.LeaseOwner) &&
                runLock.LeaseExpiresAt > now)
                return null;

            if (runLock is null)
            {
                runLock = new AIAgentRunLock
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = tenantId,
                    AgentRunId = run.Id,
                    Generation = 0
                };
                db.AIAgentRunLocks.Add(runLock);
            }

            stateMachine.Transition(run, AIAgentRunStatus.Running, now);
            run.NextAttemptAt = null;
            runLock.LeaseOwner = workerId;
            runLock.LeaseExpiresAt = now.Add(leaseDuration);
            runLock.LastHeartbeatAt = now;
            runLock.Generation++;

            run.LastEventSequence++;
            var startedEventId = Guid.CreateVersion7();
            var startedPayload = JsonSerializer.Serialize(new
            {
                runId = run.Id,
                workerId,
                leaseGeneration = runLock.Generation
            });
            db.AIAgentRunEvents.Add(new AIAgentRunEvent
            {
                Id = startedEventId,
                TenantId = tenantId,
                AgentRunId = run.Id,
                Sequence = run.LastEventSequence,
                EventType = "RunStarted",
                PayloadJson = dataProtector.Protect(
                    tenantId, "run-event", startedEventId, startedPayload),
                CreatedAt = now
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                if (transaction is not null)
                    await transaction.CommitAsync(cancellationToken);
                return ToLease(runLock);
            }
            catch (DbUpdateConcurrencyException)
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
            }
            catch (DbUpdateException exception) when (IsUniqueViolation(exception))
            {
                if (transaction is not null)
                    await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                return null;
            }
        }

        return null;
    }

    public async Task<AgentRunLease?> RenewAsync(
        AgentRunLease lease,
        DateTimeOffset now,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lease);
        Validate(lease.TenantId, lease.WorkerId, leaseDuration);
        if (lease.RunId == Guid.Empty || lease.Generation < 1)
            return null;

        var db = await tenantDbContextFactory.CreateAsync(lease.TenantId, cancellationToken);
        var runCanContinue = await db.AIAgentRuns.AnyAsync(
            x => x.Id == lease.RunId &&
                 x.Status == AIAgentRunStatus.Running &&
                 x.CancellationRequestedAt == null,
            cancellationToken);
        if (!runCanContinue)
            return null;

        var runLock = await db.AIAgentRunLocks.SingleOrDefaultAsync(
            x => x.AgentRunId == lease.RunId &&
                 x.LeaseOwner == lease.WorkerId &&
                 x.Generation == lease.Generation &&
                 x.LeaseExpiresAt > now,
            cancellationToken);
        if (runLock is null)
            return null;

        runLock.LeaseExpiresAt = now.Add(leaseDuration);
        runLock.LastHeartbeatAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToLease(runLock);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }
    }

    /// <summary>
    /// Releases a lease only when the caller still owns the matching fencing generation.
    /// Incrementing the generation invalidates any delayed work from the released worker.
    /// </summary>
    public async Task<bool> ReleaseAsync(
        AgentRunLease lease,
        DateTimeOffset releasedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (lease.TenantId == Guid.Empty || lease.RunId == Guid.Empty ||
            string.IsNullOrWhiteSpace(lease.WorkerId) || lease.Generation < 1)
            return false;

        var db = await tenantDbContextFactory.CreateAsync(lease.TenantId, cancellationToken);
        var runLock = await db.AIAgentRunLocks.SingleOrDefaultAsync(
            x => x.AgentRunId == lease.RunId &&
                 x.LeaseOwner == lease.WorkerId &&
                 x.Generation == lease.Generation,
            cancellationToken);
        if (runLock is null)
            return false;

        runLock.LeaseOwner = null;
        runLock.LeaseExpiresAt = null;
        runLock.LastHeartbeatAt = releasedAt;
        runLock.Generation++;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    /// <summary>
    /// An expired in-flight AgentRun is not blindly requeued: its last ToolCall may
    /// have an unknown external outcome. It is moved to RequiresIntervention until
    /// the tool outcomes can be reconciled safely.
    /// </summary>
    public async Task<int> RecoverExpiredLeasesAsync(
        Guid tenantId,
        DateTimeOffset now,
        int batchSize = 100,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var expiredLockIds = await db.AIAgentRunLocks.AsNoTracking()
            .Where(x => x.LeaseOwner != null && x.LeaseExpiresAt != null && x.LeaseExpiresAt <= now)
            .OrderBy(x => x.LeaseExpiresAt)
            .Select(x => x.Id)
            .Take(Math.Clamp(batchSize, 1, 500))
            .ToListAsync(cancellationToken);

        var recovered = 0;
        foreach (var lockId in expiredLockIds)
        {
            db.ChangeTracker.Clear();
            var runLock = await db.AIAgentRunLocks.SingleOrDefaultAsync(
                x => x.Id == lockId && x.LeaseOwner != null &&
                     x.LeaseExpiresAt != null && x.LeaseExpiresAt <= now,
                cancellationToken);
            if (runLock is null)
                continue;

            var run = await db.AIAgentRuns.SingleOrDefaultAsync(
                x => x.Id == runLock.AgentRunId, cancellationToken);
            runLock.LeaseOwner = null;
            runLock.LeaseExpiresAt = null;
            runLock.LastHeartbeatAt = now;
            runLock.Generation++;

            if (run is not null &&
                run.Status is AIAgentRunStatus.Running or AIAgentRunStatus.CancelRequested)
            {
                var cancelled = run.Status == AIAgentRunStatus.CancelRequested;
                stateMachine.Transition(
                    run,
                    cancelled ? AIAgentRunStatus.Cancelled : AIAgentRunStatus.RequiresIntervention,
                    now,
                    cancelled ? "agent.run.cancelled" : "agent.run.lease-expired",
                    cancelled
                        ? "The AgentRun was cancelled after its worker lease expired."
                        : "The worker lease expired before the AgentRun reached a durable completion point. Tool outcomes must be reconciled before retry.");
                var eventId = Guid.CreateVersion7();
                var payload = JsonSerializer.Serialize(new
                {
                    runId = run.Id,
                    reason = cancelled ? "cancel-requested" : "lease-expired",
                    leaseGeneration = runLock.Generation
                });
                run.LastEventSequence++;
                db.AIAgentRunEvents.Add(new AIAgentRunEvent
                {
                    Id = eventId,
                    TenantId = tenantId,
                    AgentRunId = run.Id,
                    Sequence = run.LastEventSequence,
                    EventType = cancelled ? "RunCancelled" : "RunRequiresIntervention",
                    PayloadJson = dataProtector.Protect(tenantId, "run-event", eventId, payload),
                    CreatedAt = now
                });
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                recovered++;
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear();
            }
        }

        return recovered;
    }

    private static AgentRunLease ToLease(AIAgentRunLock runLock) =>
        new(runLock.TenantId, runLock.AgentRunId, runLock.LeaseOwner!, runLock.Generation,
            runLock.LeaseExpiresAt!.Value);

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Microsoft.Data.SqlClient.SqlException
        {
            Number: 2601 or 2627
        };

    private static void Validate(Guid tenantId, string workerId, TimeSpan leaseDuration)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        ArgumentException.ThrowIfNullOrWhiteSpace(workerId);
        if (workerId.Length > 200)
            throw new ArgumentOutOfRangeException(nameof(workerId), "Worker ID cannot exceed 200 characters.");
        if (leaseDuration < TimeSpan.FromSeconds(5) || leaseDuration > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(leaseDuration), "Lease duration must be between 5 seconds and 10 minutes.");
    }
}
