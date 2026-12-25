using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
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
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.StorageGroupId)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.FromVersion)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.ToVersion)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.Status)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.StartedAt)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.CompletedAt)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.ErrorMessage)));
        Assert.NotNull(entity.FindProperty(nameof(StorageMigrationRecord.Operator)));

        var runningLease = Assert.Single(entity.GetIndexes().Where(x =>
            x.IsUnique && x.Properties.Select(p => p.Name).SequenceEqual([nameof(StorageMigrationRecord.StorageGroupId)])));
        Assert.Equal("[Status] = 1", runningLease.GetFilter());
        Assert.Equal(DeleteBehavior.Restrict, Assert.Single(entity.GetForeignKeys()).DeleteBehavior);
    }
}
