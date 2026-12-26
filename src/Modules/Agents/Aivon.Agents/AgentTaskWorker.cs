using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aivon.Agents.Runtime;

/// <summary>
/// Database-backed AgentRun worker. Each operation gets an independent DI scope;
/// the heartbeat scope never shares a DbContext with the Agent execution scope.
/// </summary>
public sealed class AgentTaskWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AgentTaskWorker> logger) : BackgroundService
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private readonly string _workerId = $"{Environment.MachineName}:{Guid.CreateVersion7():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Agent task worker {WorkerId} started.", _workerId);
        while (!stoppingToken.IsCancellationRequested)
        {
            IReadOnlyList<Guid> tenantIds;
            try
            {
                await using var discoveryScope = scopeFactory.CreateAsyncScope();
                var controlDb = discoveryScope.ServiceProvider.GetRequiredService<ControlDbContext>();
                tenantIds = await controlDb.TenantStorageBindings.AsNoTracking()
                    .Where(x => x.Status == 1 && x.Tenant.IsActive && x.StorageGroup.IsActive)
                    .Select(x => x.TenantId)
                    .Distinct()
                    .ToListAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Agent worker could not enumerate active tenant storage bindings.");
                await Task.Delay(PollInterval, timeProvider, stoppingToken);
                continue;
            }

            var didWork = 0;
            try
            {
                await Parallel.ForEachAsync(
                    tenantIds,
                    new ParallelOptions
                    {
                        MaxDegreeOfParallelism = 4,
                        CancellationToken = stoppingToken
                    },
                    async (tenantId, tenantToken) =>
                    {
                        try
                        {
                            if (await ProcessTenantAsync(tenantId, tenantToken))
                                Interlocked.Exchange(ref didWork, 1);
                        }
                        catch (OperationCanceledException) when (tenantToken.IsCancellationRequested)
                        {
                            // Host shutdown or worker cancellation.
                        }
                        catch (Exception exception)
                        {
                            logger.LogError(exception,
                                "Agent worker failed while polling tenant {TenantId}.", tenantId);
                        }
                    });
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            if (Volatile.Read(ref didWork) == 0 && !stoppingToken.IsCancellationRequested)
                await Task.Delay(PollInterval, timeProvider, stoppingToken);
        }

        logger.LogInformation("Agent task worker {WorkerId} stopped.", _workerId);
    }

    private async Task<bool> ProcessTenantAsync(Guid tenantId, CancellationToken stoppingToken)
    {
        AgentRunLease? lease;
        await using (var claimScope = scopeFactory.CreateAsyncScope())
        {
            var manager = claimScope.ServiceProvider.GetRequiredService<AgentRunLeaseManager>();
            await manager.RecoverExpiredLeasesAsync(
                tenantId, timeProvider.GetUtcNow(), cancellationToken: stoppingToken);
            lease = await manager.ClaimNextAsync(
                tenantId, _workerId, timeProvider.GetUtcNow(), LeaseDuration, stoppingToken);
        }

        if (lease is null)
            return false;

        using var executionCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        using var heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        var heartbeat = MaintainLeaseAsync(lease, executionCancellation, heartbeatCancellation.Token);

        try
        {
            await using var executionScope = scopeFactory.CreateAsyncScope();
            var executor = executionScope.ServiceProvider.GetRequiredService<AgentRunWorkerExecutor>();
            await executor.ExecuteAsync(lease, executionCancellation.Token);

            if (!stoppingToken.IsCancellationRequested)
            {
                await using var releaseScope = scopeFactory.CreateAsyncScope();
                var manager = releaseScope.ServiceProvider.GetRequiredService<AgentRunLeaseManager>();
                await manager.ReleaseAsync(lease, timeProvider.GetUtcNow(), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Leave the lease to expire. Recovery must not assume that interrupted
            // external tool calls are safe to replay.
        }
        finally
        {
            heartbeatCancellation.Cancel();
            try
            {
                await heartbeat;
            }
            catch (OperationCanceledException) when (heartbeatCancellation.IsCancellationRequested)
            {
                // Expected when execution completes or the host is stopping.
            }
        }

        return true;
    }

    private async Task MaintainLeaseAsync(
        AgentRunLease lease,
        CancellationTokenSource executionCancellation,
        CancellationToken cancellationToken)
    {
        await using var heartbeatScope = scopeFactory.CreateAsyncScope();
        var manager = heartbeatScope.ServiceProvider.GetRequiredService<AgentRunLeaseManager>();
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(HeartbeatInterval, timeProvider, cancellationToken);
            var renewed = await manager.RenewAsync(
                lease, timeProvider.GetUtcNow(), LeaseDuration, cancellationToken);
            if (renewed is not null)
                continue;

            logger.LogWarning(
                "AgentRun {RunId} lost lease generation {Generation} on worker {WorkerId}.",
                lease.RunId, lease.Generation, lease.WorkerId);
            executionCancellation.Cancel();
            return;
        }
    }
}
