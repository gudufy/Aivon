using Aivon.ControlPlane.Entities;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

/// <summary>
/// Explicit migration operation for one storage group. This service is intentionally
/// not invoked by web-host startup; a deployment job or dedicated migration worker calls it.
/// </summary>
public interface ITenantDatabaseMigrator
{
    Task MigrateAsync(Guid storageGroupId, CancellationToken cancellationToken);
}

internal sealed class TenantDatabaseMigrator(
    ControlDbContext controlDb,
    ITenantDbContextFactory tenantDbContextFactory) : ITenantDatabaseMigrator
{
    private const string MigrationOperator = "MigrationWorker";

    public async Task MigrateAsync(Guid storageGroupId, CancellationToken cancellationToken)
    {
        if (storageGroupId == Guid.Empty)
            throw new ArgumentException("Storage group ID cannot be empty.", nameof(storageGroupId));

        var group = await controlDb.TenantStorageGroups.AsNoTracking()
            .Where(x => x.Id == storageGroupId && x.IsActive)
            .Select(x => new { x.Id, x.Mode, x.Provider })
            .SingleOrDefaultAsync(cancellationToken);

        if (group is null)
            throw new InvalidOperationException($"Active storage group '{storageGroupId}' was not found.");
        if (!string.Equals(group.Provider, "SqlServer", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Database provider '{group.Provider}' is not supported.");
        if (!Enum.IsDefined(typeof(Aivon.Tenancy.TenantDatabaseMode), group.Mode))
            throw new InvalidOperationException($"Storage group '{storageGroupId}' has an invalid database mode.");

        var tenantIds = await controlDb.TenantStorageBindings.AsNoTracking()
            .Where(x => x.StorageGroupId == storageGroupId && x.Status == 1 && x.Tenant.IsActive)
            .OrderBy(x => x.TenantId)
            .Select(x => x.TenantId)
            .ToListAsync(cancellationToken);

        if (tenantIds.Count == 0)
            throw new InvalidOperationException($"Storage group '{storageGroupId}' has no active tenant binding.");

        var mode = (Aivon.Tenancy.TenantDatabaseMode)group.Mode;
        if (mode == Aivon.Tenancy.TenantDatabaseMode.Dedicated && tenantIds.Count != 1)
            throw new InvalidOperationException("A Dedicated storage group must have exactly one active tenant binding.");

        // Shared groups have many bindings but share one physical schema. Creating one
        // context for any active tenant resolves the same StorageGroup connection.
        await using var tenantDb = await tenantDbContextFactory.CreateAsync(tenantIds[0], cancellationToken);
        var migrations = tenantDb.Database.GetMigrations().ToArray();
        if (migrations.Length == 0)
            throw new InvalidOperationException(
                "No tenant database migrations were found. Generate migrations from the complete set of active tenant model contributors before running this operation.");

        var applied = (await tenantDb.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        var pending = (await tenantDb.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();
        var fromVersion = applied.LastOrDefault() ?? "0";
        if (pending.Length == 0)
            return;

        var toVersion = pending[^1];

        var record = new StorageMigrationRecord
        {
            Id = Guid.NewGuid(),
            StorageGroupId = storageGroupId,
            FromVersion = fromVersion,
            ToVersion = toVersion,
            Status = StorageMigrationStatus.Running,
            StartedAt = DateTimeOffset.UtcNow,
            Operator = MigrationOperator
        };
        controlDb.StorageMigrationRecords.Add(record);

        try
        {
            // The filtered unique index on Running records prevents two workers from
            // migrating the same StorageGroup concurrently, including across processes.
            await controlDb.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            controlDb.Entry(record).State = EntityState.Detached;
            throw new InvalidOperationException(
                $"A migration is already running or could not be reserved for storage group '{storageGroupId}'.",
                exception);
        }

        try
        {
            await tenantDb.Database.MigrateAsync(cancellationToken);
            record.Status = StorageMigrationStatus.Succeeded;
            record.CompletedAt = DateTimeOffset.UtcNow;
            await controlDb.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            record.Status = StorageMigrationStatus.Failed;
            record.CompletedAt = DateTimeOffset.UtcNow;
            record.ErrorMessage = Truncate(exception.ToString(), 4000);
            try
            {
                // Persist failure even when the caller's token was cancelled.
                await controlDb.SaveChangesAsync(CancellationToken.None);
            }
            catch
            {
                // Preserve the original migration exception; the worker's logs retain it.
            }
            throw;
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
