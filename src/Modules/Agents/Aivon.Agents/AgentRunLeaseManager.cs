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
/// Owns database-backed AgentRun leases. LeaseGeneration is a fencing token:
/// every successful claim/heartbeat advances it, invalidating stale workers.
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
            var run = await db.AIAgentRuns
                .Where(x => x.Status == AIAgentRunStatus.Queued)
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (run is null)
                return null;

            stateMachine.Transition(run, AIAgentRunStatus.Running, now);
            run.LeaseOwner = workerId;
            run.LeaseExpiresAt = now.Add(leaseDuration);
            run.LastHeartbeatAt = now;
            run.LeaseGeneration++;

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return ToLease(run);
            }
            catch (DbUpdateConcurrencyException)
            {
                db.Entry(run).State = EntityState.Detached;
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
        var run = await db.AIAgentRuns.SingleOrDefaultAsync(
            x => x.Id == lease.RunId &&
                 x.Status == AIAgentRunStatus.Running &&
                 x.LeaseOwner == lease.WorkerId &&
                 x.LeaseGeneration == lease.Generation &&
                 x.LeaseExpiresAt > now,
            cancellationToken);
        if (run is null)
            return null;

        run.LeaseGeneration++;
        run.LeaseExpiresAt = now.Add(leaseDuration);
        run.LastHeartbeatAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return ToLease(run);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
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
        var expiredRuns = await db.AIAgentRuns
            .Where(x => x.Status == AIAgentRunStatus.Running &&
                        x.LeaseExpiresAt != null && x.LeaseExpiresAt <= now)
            .OrderBy(x => x.LeaseExpiresAt)
            .Take(Math.Clamp(batchSize, 1, 500))
            .ToListAsync(cancellationToken);

        var recovered = 0;
        foreach (var run in expiredRuns)
        {
            stateMachine.Transition(
                run,
                AIAgentRunStatus.RequiresIntervention,
                now,
                "agent.run.lease-expired",
                "The worker lease expired before the AgentRun reached a durable completion point. Tool outcomes must be reconciled before retry.");
            var eventId = Guid.CreateVersion7();
            var payload = JsonSerializer.Serialize(new
            {
                runId = run.Id,
                reason = "lease-expired",
                leaseGeneration = run.LeaseGeneration
            });
            run.LastEventSequence++;
            db.AIAgentRunEvents.Add(new AIAgentRunEvent
            {
                Id = eventId,
                TenantId = tenantId,
                AgentRunId = run.Id,
                Sequence = run.LastEventSequence,
                EventType = "RunRequiresIntervention",
                PayloadJson = dataProtector.Protect(tenantId, "run-event", eventId, payload),
                CreatedAt = now
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                recovered++;
            }
            catch (DbUpdateConcurrencyException)
            {
                foreach (var entry in db.ChangeTracker.Entries()
                             .Where(x => x.State == EntityState.Added ||
                                         x.Entity == run)
                             .ToArray())
                    entry.State = EntityState.Detached;
            }
        }

        return recovered;
    }

    private static AgentRunLease ToLease(AIAgentRun run) =>
        new(run.TenantId, run.Id, run.LeaseOwner!, run.LeaseGeneration, run.LeaseExpiresAt!.Value);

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
