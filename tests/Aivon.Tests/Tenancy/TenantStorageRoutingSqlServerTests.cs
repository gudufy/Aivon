using Aivon.ControlPlane;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Infrastructure;
using Aivon.Tenancy;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantStorageRoutingSqlServerTests
{
    [Fact]
    public async Task Shared_and_dedicated_storage_groups_route_to_their_physical_databases()
    {
        var controlConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        var sharedConnection = Environment.GetEnvironmentVariable("AIVON_SHARED_TENANT_TEST_CONNECTION");
        var dedicatedConnection = Environment.GetEnvironmentVariable("AIVON_DEDICATED_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(controlConnection) ||
            string.IsNullOrWhiteSpace(sharedConnection) ||
            string.IsNullOrWhiteSpace(dedicatedConnection))
            return; // Local unit-test runs may omit SQL Server; CI always supplies all connections.

        var routingControlConnection = WithDatabase(controlConnection, "AivonRoutingControlIntegration");
        var sharedTenantA = Guid.CreateVersion7();
        var sharedTenantB = Guid.CreateVersion7();
        var dedicatedTenant = Guid.CreateVersion7();
        var sharedGroupId = Guid.CreateVersion7();
        var dedicatedGroupId = Guid.CreateVersion7();

        var controlOptions = new DbContextOptionsBuilder<ControlDbContext>()
            .UseSqlServer(routingControlConnection, sql => sql.MigrationsAssembly("Aivon.Migrations.Control"))
            .Options;

        await using (var setup = new ControlDbContext(controlOptions))
        {
            await setup.Database.MigrateAsync();
            setup.Tenants.AddRange(
                new TenantRecord { Id = sharedTenantA, Key = $"shared-a-{sharedTenantA:N}", Name = "Shared A" },
                new TenantRecord { Id = sharedTenantB, Key = $"shared-b-{sharedTenantB:N}", Name = "Shared B" },
                new TenantRecord { Id = dedicatedTenant, Key = $"dedicated-{dedicatedTenant:N}", Name = "Dedicated" });
            setup.TenantStorageGroups.AddRange(
                new TenantStorageGroupRecord
                {
                    Id = sharedGroupId, Name = "Shared integration group",
                    Mode = (int)TenantDatabaseMode.Shared, Provider = "SqlServer",
                    SecretReference = "shared-integration"
                },
                new TenantStorageGroupRecord
                {
                    Id = dedicatedGroupId, Name = "Dedicated integration group",
                    Mode = (int)TenantDatabaseMode.Dedicated, Provider = "SqlServer",
                    SecretReference = "dedicated-integration"
                });
            setup.TenantStorageBindings.AddRange(
                new TenantStorageRecord { TenantId = sharedTenantA, StorageGroupId = sharedGroupId, BindingVersion = 1, Status = 1 },
                new TenantStorageRecord { TenantId = sharedTenantB, StorageGroupId = sharedGroupId, BindingVersion = 1, Status = 1 },
                new TenantStorageRecord { TenantId = dedicatedTenant, StorageGroupId = dedicatedGroupId, BindingVersion = 1, Status = 1 });
            await setup.SaveChangesAsync();
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["TenantStorage:Connections:shared-integration"] = sharedConnection,
                ["TenantStorage:Connections:dedicated-integration"] = dedicatedConnection
            }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddAivonControlPlane(routingControlConnection);
        services.AddScoped<ITenantModelContributor, CrmTenantModelContributor>();
        services.AddAivonTenantDatabaseMigrationExecution();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var resolver = scope.ServiceProvider.GetRequiredService<ITenantStorageResolver>();

        var bindingA = await resolver.ResolveAsync(sharedTenantA, CancellationToken.None);
        var bindingB = await resolver.ResolveAsync(sharedTenantB, CancellationToken.None);
        Assert.Equal(TenantDatabaseMode.Shared, bindingA.Mode);
        Assert.Equal(bindingA.StorageGroupId, bindingB.StorageGroupId);
        Assert.Equal(bindingA.SecretReference, bindingB.SecretReference);

        var batchRunner = scope.ServiceProvider.GetRequiredService<ITenantDatabaseMigrationBatchRunner>();
        var migrationResults = await batchRunner.MigrateAllAsync(2, CancellationToken.None);
        Assert.Equal(2, migrationResults.Count);
        Assert.All(migrationResults, result => Assert.True(result.Succeeded, result.ErrorMessage));

        var controlDb = scope.ServiceProvider.GetRequiredService<ControlDbContext>();
        var repeatedResults = await batchRunner.MigrateAllAsync(2, CancellationToken.None);
        Assert.Equal(2, repeatedResults.Count);
        Assert.All(repeatedResults, result => Assert.True(result.Succeeded, result.ErrorMessage));

        var staleRecord = new StorageMigrationRecord
        {
            Id = Guid.CreateVersion7(),
            StorageGroupId = sharedGroupId,
            FromVersion = "before-crash",
            ToVersion = "target",
            Status = StorageMigrationStatus.Running,
            StartedAt = DateTimeOffset.UtcNow.AddHours(-2),
            LastHeartbeatAt = DateTimeOffset.UtcNow.AddHours(-2),
            LeaseExpiresAt = DateTimeOffset.UtcNow.AddHours(-1),
            WorkerId = Guid.CreateVersion7(),
            Attempt = 1,
            Operator = "CrashedWorker"
        };
        controlDb.StorageMigrationRecords.Add(staleRecord);
        await controlDb.SaveChangesAsync();

        var recoveryResults = await batchRunner.MigrateAllAsync(2, CancellationToken.None);
        Assert.Equal(2, recoveryResults.Count);
        Assert.All(recoveryResults, result => Assert.True(result.Succeeded, result.ErrorMessage));

        var migrationRecords = await controlDb.StorageMigrationRecords.AsNoTracking().ToListAsync();
        Assert.Equal(3, migrationRecords.Count);
        var recoveredRecord = migrationRecords.Single(x => x.Id == staleRecord.Id);
        Assert.Equal(StorageMigrationStatus.Succeeded, recoveredRecord.Status);
        Assert.NotNull(recoveredRecord.CompletedAt);
        Assert.Null(recoveredRecord.LeaseExpiresAt);
        Assert.All(migrationRecords, record => Assert.Equal(StorageMigrationStatus.Succeeded, record.Status));
        Assert.Equal(2, migrationRecords.Count(record => record.StorageGroupId == sharedGroupId));
        Assert.Single(migrationRecords, record => record.StorageGroupId == dedicatedGroupId);

        var dedicatedBinding = await resolver.ResolveAsync(dedicatedTenant, CancellationToken.None);
        Assert.Equal(TenantDatabaseMode.Dedicated, dedicatedBinding.Mode);
        await using var tenantScopeA = provider.CreateAsyncScope();
        await using var tenantScopeB = provider.CreateAsyncScope();
        await using var dedicatedScope = provider.CreateAsyncScope();
        var sharedDbA = await tenantScopeA.ServiceProvider.GetRequiredService<ITenantDbContextFactory>()
            .CreateAsync(sharedTenantA, CancellationToken.None);
        var sharedDbB = await tenantScopeB.ServiceProvider.GetRequiredService<ITenantDbContextFactory>()
            .CreateAsync(sharedTenantB, CancellationToken.None);
        var dedicatedDb = await dedicatedScope.ServiceProvider.GetRequiredService<ITenantDbContextFactory>()
            .CreateAsync(dedicatedTenant, CancellationToken.None);
        Assert.Equal(sharedDbA.Database.GetDbConnection().Database, sharedDbB.Database.GetDbConnection().Database);
        Assert.Equal("AivonSharedRouting", sharedDbA.Database.GetDbConnection().Database);
        Assert.Equal("AivonDedicatedRouting", dedicatedDb.Database.GetDbConnection().Database);
        Assert.NotEqual(sharedDbA.Database.GetDbConnection().Database, dedicatedDb.Database.GetDbConnection().Database);

        var sharedTableCount = await sharedDbA.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'CRM_Customers'").SingleAsync();
        var dedicatedTableCount = await dedicatedDb.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'CRM_Customers'").SingleAsync();
        Assert.Equal(1, sharedTableCount);
        Assert.Equal(1, dedicatedTableCount);

        var extraDedicatedTenant = Guid.CreateVersion7();
        controlDb.Tenants.Add(new TenantRecord
        {
            Id = extraDedicatedTenant,
            Key = $"dedicated-extra-{extraDedicatedTenant:N}",
            Name = "Invalid second dedicated tenant"
        });
        controlDb.TenantStorageBindings.Add(new TenantStorageRecord
        {
            TenantId = extraDedicatedTenant,
            StorageGroupId = dedicatedGroupId,
            BindingVersion = 1,
            Status = 1
        });
        await controlDb.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => resolver.ResolveAsync(dedicatedTenant, CancellationToken.None));

        var invalidBinding = await controlDb.TenantStorageBindings.SingleAsync(
            x => x.TenantId == extraDedicatedTenant);
        invalidBinding.Status = 2;
        await controlDb.SaveChangesAsync();
    }
    private static string WithDatabase(string connectionString, string databaseName)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = databaseName };
        return builder.ConnectionString;
    }

}
