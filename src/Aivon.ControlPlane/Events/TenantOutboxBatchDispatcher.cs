using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aivon.ControlPlane.Events;

internal sealed class TenantOutboxBatchDispatcher(
    IDbContextFactory<ControlDbContext> controlDbContextFactory,
    IServiceScopeFactory scopeFactory,
    ILogger<TenantOutboxBatchDispatcher> logger) : IOutboxBatchDispatcher
{
    public async Task<IReadOnlyList<OutboxDispatchResult>> DispatchAllAsync(
        int maxConcurrency = 4,
        int batchSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (maxConcurrency is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(maxConcurrency));
        if (batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));

        await using var controlDb = await controlDbContextFactory.CreateDbContextAsync(cancellationToken);
        var tenantIds = await controlDb.TenantStorageBindings.AsNoTracking()
            .Where(x => x.Status == 1 && x.Tenant.IsActive && x.StorageGroup.IsActive)
            .Select(x => x.TenantId)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);

        using var semaphore = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var tasks = tenantIds.Select(async tenantId =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher>();
                return await dispatcher.DispatchTenantAsync(tenantId, batchSize, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Outbox dispatch failed for tenant {TenantId}.", tenantId);
                return new OutboxDispatchResult(tenantId, 0, 0, 0, exception.Message);
            }
            finally
            {
                semaphore.Release();
            }
        });

        return await Task.WhenAll(tasks);
    }
}
