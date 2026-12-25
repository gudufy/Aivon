using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.ControlPlane.Persistence;

public sealed record StorageGroupMigrationResult(Guid StorageGroupId, bool Succeeded, string? ErrorMessage);

/// <summary>Runs schema migrations for every active storage group with bounded concurrency.</summary>
public interface ITenantDatabaseMigrationBatchRunner
{
    Task<IReadOnlyList<StorageGroupMigrationResult>> MigrateAllAsync(
        int maxConcurrency,
        CancellationToken cancellationToken);
}

internal sealed class TenantDatabaseMigrationBatchRunner(
    ControlDbContext controlDb,
    IServiceScopeFactory scopeFactory) : ITenantDatabaseMigrationBatchRunner
{
    public async Task<IReadOnlyList<StorageGroupMigrationResult>> MigrateAllAsync(
        int maxConcurrency,
        CancellationToken cancellationToken)
    {
        if (maxConcurrency < 1)
            throw new ArgumentOutOfRangeException(nameof(maxConcurrency), "Maximum concurrency must be at least one.");

        var storageGroupIds = await controlDb.TenantStorageGroups.AsNoTracking()
            .Where(group => group.IsActive &&
                group.Bindings.Any(binding => binding.Status == 1 && binding.Tenant.IsActive))
            .OrderBy(group => group.Id)
            .Select(group => group.Id)
            .ToListAsync(cancellationToken);

        using var concurrencyGate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var tasks = storageGroupIds.Select(async storageGroupId =>
        {
            await concurrencyGate.WaitAsync(cancellationToken);
            try
            {
                // Each storage group gets its own DI scope and DbContext instances.
                // EF DbContext is not thread-safe; sharing the batch runner's scope
                // across concurrent migrations would cause unsafe concurrent operations.
                await using var scope = scopeFactory.CreateAsyncScope();
                var migrator = scope.ServiceProvider.GetRequiredService<ITenantDatabaseMigrator>();
                await migrator.MigrateAsync(storageGroupId, cancellationToken);
                return new StorageGroupMigrationResult(storageGroupId, true, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                // One failed database must not prevent independent storage groups from upgrading.
                var error = exception.ToString();
                return new StorageGroupMigrationResult(storageGroupId, false,
                    error.Length <= 4000 ? error : error[..4000]);
            }
            finally
            {
                concurrencyGate.Release();
            }
        });

        return await Task.WhenAll(tasks);
    }
}
