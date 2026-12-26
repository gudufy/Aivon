using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class StorageMigrationRecordModelTests
{
    [Fact]
    public void Migration_records_are_control_plane_owned_and_running_attempt_is_unique_per_storage_group()
    {
        var options = new DbContextOptionsBuilder<ControlDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        using var db = new ControlDbContext(options);

        var entity = db.Model.FindEntityType(typeof(StorageMigrationRecord))!;
        Assert.Equal("StorageMigrationRecords", entity.GetTableName());

        foreach (var property in new[]
        {
            nameof(StorageMigrationRecord.StorageGroupId),
            nameof(StorageMigrationRecord.DatabaseId),
            nameof(StorageMigrationRecord.TenantId),
            nameof(StorageMigrationRecord.ModuleId),
            nameof(StorageMigrationRecord.PluginId),
            nameof(StorageMigrationRecord.ArtifactHash),
            nameof(StorageMigrationRecord.FromVersion),
            nameof(StorageMigrationRecord.ToVersion),
            nameof(StorageMigrationRecord.Status),
            nameof(StorageMigrationRecord.StartedAt),
            nameof(StorageMigrationRecord.LastHeartbeatAt),
            nameof(StorageMigrationRecord.LeaseExpiresAt),
            nameof(StorageMigrationRecord.WorkerId),
            nameof(StorageMigrationRecord.Attempt),
            nameof(StorageMigrationRecord.CompletedAt),
            nameof(StorageMigrationRecord.ErrorMessage),
            nameof(StorageMigrationRecord.Operator)
        })
            Assert.NotNull(entity.FindProperty(property));

        Assert.True(entity.FindProperty(nameof(StorageMigrationRecord.Status))!.IsConcurrencyToken);
        Assert.True(entity.FindProperty(nameof(StorageMigrationRecord.WorkerId))!.IsConcurrencyToken);

        var runningLease = Assert.Single(entity.GetIndexes(), x =>
            x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual([nameof(StorageMigrationRecord.StorageGroupId)]));
        Assert.Equal("[Status] = 1", runningLease.GetFilter());

        var storageGroupForeignKey = Assert.Single(entity.GetForeignKeys(), x =>
            x.Properties.Select(p => p.Name).SequenceEqual([nameof(StorageMigrationRecord.StorageGroupId)]));
        Assert.Equal(DeleteBehavior.Restrict, storageGroupForeignKey.DeleteBehavior);

        var tenantForeignKey = Assert.Single(entity.GetForeignKeys(), x =>
            x.Properties.Select(p => p.Name).SequenceEqual([nameof(StorageMigrationRecord.TenantId)]));
        Assert.Equal(DeleteBehavior.Restrict, tenantForeignKey.DeleteBehavior);
    }
}
