using System.Security.Cryptography;
using Aivon.ControlPlane.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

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
    IDbContextFactory<ControlDbContext> controlDbFactory,
    ITenantDbContextFactory tenantDbContextFactory) : ITenantDatabaseMigrator
{
    private const string MigrationOperator = "MigrationWorker";
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromMinutes(1);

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

        await using var tenantDb = await tenantDbContextFactory.CreateAsync(tenantIds[0], cancellationToken);
        var migrations = tenantDb.Database.GetMigrations().ToArray();
        if (migrations.Length == 0)
            throw new InvalidOperationException(
                "No tenant database migrations were found. Generate migrations from the complete set of active tenant model contributors before running this operation.");

        var applied = (await tenantDb.Database.GetAppliedMigrationsAsync(cancellationToken)).ToArray();
        var pending = (await tenantDb.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();
        var now = DateTimeOffset.UtcNow;

        if (pending.Length == 0)
        {
            // A worker may have applied the tenant schema and crashed before recording
            // success in Control DB. Reconcile an expired lease from the database truth.
            await ExpiredRunningRecords(storageGroupId, now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, StorageMigrationStatus.Succeeded)
                    .SetProperty(x => x.CompletedAt, now)
                    .SetProperty(x => x.LastHeartbeatAt, now)
                    .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(x => x.ErrorMessage, (string?)null), cancellationToken);
            return;
        }

        // If the database still has pending migrations and the previous worker's lease
        // expired, that attempt did not finish. Mark it failed before reserving a retry.
        await ExpiredRunningRecords(storageGroupId, now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, StorageMigrationStatus.Failed)
                .SetProperty(x => x.CompletedAt, now)
                .SetProperty(x => x.LastHeartbeatAt, now)
                .SetProperty(x => x.LeaseExpiresAt, (DateTimeOffset?)null)
                .SetProperty(x => x.ErrorMessage, "Migration worker lease expired before completion; a new attempt may retry."),
                cancellationToken);

        var workerId = Guid.CreateVersion7();
        var attempt = await controlDb.StorageMigrationRecords.CountAsync(
            x => x.StorageGroupId == storageGroupId, cancellationToken) + 1;
        var record = new StorageMigrationRecord
        {
            Id = Guid.CreateVersion7(),
            StorageGroupId = storageGroupId,
            TenantId = mode == Aivon.Tenancy.TenantDatabaseMode.Dedicated ? tenantIds[0] : null,
            ArtifactHash = GetMigrationArtifactHash(tenantDb),
            FromVersion = applied.LastOrDefault() ?? "0",
            ToVersion = pending[^1],
            Status = StorageMigrationStatus.Running,
            StartedAt = now,
            LastHeartbeatAt = now,
            LeaseExpiresAt = now.Add(LeaseDuration),
            WorkerId = workerId,
            Attempt = attempt,
            Operator = MigrationOperator
        };
        controlDb.StorageMigrationRecords.Add(record);

        try
        {
            // The filtered unique index on Running records is the cross-process lock.
            await controlDb.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            controlDb.Entry(record).State = EntityState.Detached;
            throw new InvalidOperationException(
                $"A migration is already running or could not be reserved for storage group '{storageGroupId}'.",
                exception);
        }

        using var heartbeatCts = new CancellationTokenSource();
        using var migrationCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeatTask = MaintainLeaseAsync(record.Id, workerId, heartbeatCts.Token);

        try
        {
            var migrationTask = tenantDb.Database.MigrateAsync(migrationCts.Token);
            var firstCompleted = await Task.WhenAny(migrationTask, heartbeatTask);
            if (firstCompleted == heartbeatTask)
            {
                migrationCts.Cancel();
                await heartbeatTask;
                throw new InvalidOperationException($"Migration lease for storage group '{storageGroupId}' stopped unexpectedly.");
            }

            await migrationTask;
            heartbeatCts.Cancel();
            await StopHeartbeatAsync(heartbeatTask);

            var completedAt = DateTimeOffset.UtcNow;
            record.Status = StorageMigrationStatus.Succeeded;
            record.CompletedAt = completedAt;
            record.LastHeartbeatAt = completedAt;
            record.LeaseExpiresAt = null;
            await controlDb.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            migrationCts.Cancel();
            heartbeatCts.Cancel();
            await IgnoreHeartbeatFailureAsync(heartbeatTask);

            record.Status = StorageMigrationStatus.Failed;
            record.CompletedAt = DateTimeOffset.UtcNow;
            record.LastHeartbeatAt = record.CompletedAt;
            record.LeaseExpiresAt = null;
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

    private IQueryable<StorageMigrationRecord> ExpiredRunningRecords(Guid storageGroupId, DateTimeOffset now) =>
        controlDb.StorageMigrationRecords.Where(x =>
            x.StorageGroupId == storageGroupId &&
            x.Status == StorageMigrationStatus.Running &&
            ((x.LeaseExpiresAt != null && x.LeaseExpiresAt <= now) ||
             (x.LeaseExpiresAt == null && x.StartedAt <= now.Subtract(LeaseDuration))));

    private async Task MaintainLeaseAsync(Guid recordId, Guid workerId, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(HeartbeatInterval);
        while (await timer.WaitForNextTickAsync(cancellationToken))
        {
            await using var db = await controlDbFactory.CreateDbContextAsync(cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var updated = await db.StorageMigrationRecords
                .Where(x => x.Id == recordId &&
                            x.WorkerId == workerId &&
                            x.Status == StorageMigrationStatus.Running)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.LastHeartbeatAt, now)
                    .SetProperty(x => x.LeaseExpiresAt, now.Add(LeaseDuration)), cancellationToken);

            if (updated != 1)
                throw new InvalidOperationException($"Migration lease for record '{recordId}' was lost.");
        }
    }

    private static async Task StopHeartbeatAsync(Task heartbeatTask)
    {
        try { await heartbeatTask; }
        catch (OperationCanceledException) { }
    }

    private static async Task IgnoreHeartbeatFailureAsync(Task heartbeatTask)
    {
        try { await heartbeatTask; }
        catch { }
    }

    private static string? GetMigrationArtifactHash(TenantDbContext tenantDb)
    {
        var assembly = tenantDb.GetService<IMigrationsAssembly>().Assembly;
        var location = assembly.Location;
        if (string.IsNullOrWhiteSpace(location) || !File.Exists(location))
            return null;
        using var stream = File.OpenRead(location);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
