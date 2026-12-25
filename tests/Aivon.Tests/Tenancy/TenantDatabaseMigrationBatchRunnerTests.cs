using System.Collections.Concurrent;
using Aivon.ControlPlane;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantDatabaseMigrationBatchRunnerTests
{
    [Fact]
    public async Task Batch_runner_migrates_each_active_storage_group_once_and_continues_after_failure()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var failedGroupId = Guid.NewGuid();
        var groupA = new TenantStorageGroupRecord
        {
            Id = Guid.NewGuid(), Name = "Shared A", Mode = (int)TenantDatabaseMode.Shared,
            Provider = "SqlServer", SecretReference = "shared-a"
        };
        var groupB = new TenantStorageGroupRecord
        {
            Id = failedGroupId, Name = "Dedicated B", Mode = (int)TenantDatabaseMode.Dedicated,
            Provider = "SqlServer", SecretReference = "dedicated-b"
        };
        var tenantA = new TenantRecord { Id = Guid.NewGuid(), Key = "a", Name = "Tenant A" };
        var tenantB = new TenantRecord { Id = Guid.NewGuid(), Key = "b", Name = "Tenant B" };
        var tenantC = new TenantRecord { Id = Guid.NewGuid(), Key = "c", Name = "Tenant C" };

        var services = new ServiceCollection();
        services.AddDbContext<ControlDbContext>(options => options.UseInMemoryDatabase(databaseName));
        var fakeMigrator = new RecordingMigrator(failedGroupId);
        services.AddAivonTenantDatabaseMigrationExecution();
        services.AddScoped<ITenantDatabaseMigrator>(_ => fakeMigrator);

        await using var provider = services.BuildServiceProvider();
        await using (var seedScope = provider.CreateAsyncScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<ControlDbContext>();
            db.TenantStorageGroups.AddRange(groupA, groupB);
            db.Tenants.AddRange(tenantA, tenantB, tenantC);
            db.TenantStorageBindings.AddRange(
                Binding(tenantA, groupA), Binding(tenantB, groupA), Binding(tenantC, groupB));
            await db.SaveChangesAsync();
        }

        await using var scope = provider.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ITenantDatabaseMigrationBatchRunner>();
        var results = await runner.MigrateAllAsync(2, CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal(2, fakeMigrator.Calls.Count);
        Assert.Equal(1, fakeMigrator.Calls[groupA.Id]);
        Assert.Equal(1, fakeMigrator.Calls[groupB.Id]);
        Assert.Contains(results, x => x.StorageGroupId == groupA.Id && x.Succeeded);
        Assert.Contains(results, x => x.StorageGroupId == groupB.Id && !x.Succeeded);
    }

    [Fact]
    public async Task Batch_runner_rejects_zero_concurrency()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ControlDbContext>(options =>
            options.UseInMemoryDatabase(Guid.NewGuid().ToString("N")));
        services.AddAivonTenantDatabaseMigrationExecution();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var runner = scope.ServiceProvider.GetRequiredService<ITenantDatabaseMigrationBatchRunner>();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            runner.MigrateAllAsync(0, CancellationToken.None));
    }

    private static TenantStorageRecord Binding(TenantRecord tenant, TenantStorageGroupRecord group) =>
        new()
        {
            TenantId = tenant.Id, Tenant = tenant, StorageGroupId = group.Id, StorageGroup = group,
            BindingVersion = 1, Status = 1
        };

    private sealed class RecordingMigrator(Guid failedGroupId) : ITenantDatabaseMigrator
    {
        public ConcurrentDictionary<Guid, int> Calls { get; } = new();

        public Task MigrateAsync(Guid storageGroupId, CancellationToken cancellationToken)
        {
            Calls.AddOrUpdate(storageGroupId, 1, (_, count) => count + 1);
            if (storageGroupId == failedGroupId)
                throw new InvalidOperationException("Simulated migration failure.");
            return Task.CompletedTask;
        }
    }
}
