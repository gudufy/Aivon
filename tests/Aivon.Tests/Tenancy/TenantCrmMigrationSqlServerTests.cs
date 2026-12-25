using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Aivon.Crm.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantCrmMigrationSqlServerTests
{
    [Fact]
    public async Task Crm_migration_enforces_schema_and_tenant_isolation_on_sql_server()
    {
        var connectionString = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            return; // Local unit-test runs may omit SQL Server; CI always supplies it.

        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        await using (var db = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
        {
            var preservedAuditId = Guid.CreateVersion7();
            var now = DateTimeOffset.UtcNow;
            await db.Database.MigrateAsync("20261225111500_AddOutboxLeases");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO [CapabilityAudits]
                    ([Id], [TenantId], [CapabilityId], [ContractVersion], [ActorId], [CallerType], [CallerId],
                     [CorrelationId], [OperationId], [InputType], [InputHash], [ResultType], [ResultStatus],
                     [StartedAt], [CompletedAt])
                VALUES
                    ({preservedAuditId}, {tenantA}, {"test.capability"}, {1}, {Guid.Empty}, {"Test"}, {null},
                     {Guid.CreateVersion7()}, {Guid.CreateVersion7()}, {"TestInput"}, {new string('A', 64)},
                     {"TestResult"}, {"Succeeded"}, {now}, {now});
                """);
            await db.Database.MigrateAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());

            var preservedAudit = await db.AuditRecords.IgnoreQueryFilters()
                .SingleAsync(x => x.Id == preservedAuditId);
            Assert.Equal("test.capability", preservedAudit.CapabilityId);

            var tables = await db.Database.SqlQueryRaw<string>(
                "SELECT name AS [Value] FROM sys.tables WHERE is_ms_shipped = 0")
                .ToListAsync();

            Assert.Contains("CRM_Customers", tables);
            Assert.Contains("CRM_CustomerContacts", tables);
            Assert.Contains("CRM_CustomerFollowUps", tables);
            Assert.Contains("CRM_CustomerTags", tables);
            Assert.Contains("CRM_CustomerTagMappings", tables);
            Assert.Contains("AuditRecords", tables);
            Assert.Contains("AuditDataChanges", tables);
            Assert.Contains("OutboxMessages", tables);
            Assert.Contains("CapabilityIdempotencyRecords", tables);

            var customerCodeIndexCount = await db.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS [Value]
                FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.CRM_Customers')
                  AND name = N'IX_CRM_Customers_TenantId_Code'
                  AND is_unique = 1
                """)
                .SingleAsync();
            Assert.Equal(1, customerCodeIndexCount);

            var contactForeignKeyColumnCount = await db.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS [Value]
                FROM sys.foreign_key_columns fkc
                INNER JOIN sys.foreign_keys fk ON fk.object_id = fkc.constraint_object_id
                WHERE fk.parent_object_id = OBJECT_ID(N'dbo.CRM_CustomerContacts')
                  AND fk.referenced_object_id = OBJECT_ID(N'dbo.CRM_Customers')
                """)
                .SingleAsync();
            Assert.Equal(2, contactForeignKeyColumnCount);

            var customer = new Customer(
                Guid.CreateVersion7(),
                tenantA,
                "C-TEST-001",
                "Tenant A Customer",
                CustomerType.Company,
                Guid.CreateVersion7(),
                DateTimeOffset.UtcNow);
            db.Add(customer);
            await db.SaveChangesAsync();
        }

        await using (var tenantBContext = new TenantDbContext(options, tenantB, [new CrmTenantModelContributor()]))
        {
            Assert.Empty(await tenantBContext.Set<Customer>().ToListAsync());

            var crossTenantContact = new CustomerContact(
                Guid.CreateVersion7(),
                tenantB,
                await GetCustomerIdAsync(options, tenantA),
                "Cross Tenant Contact",
                DateTimeOffset.UtcNow);
            tenantBContext.Add(crossTenantContact);
            await Assert.ThrowsAsync<DbUpdateException>(() => tenantBContext.SaveChangesAsync());
        }
    }

    private static async Task<Guid> GetCustomerIdAsync(DbContextOptions<TenantDbContext> options, Guid tenantId)
    {
        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        return await db.Set<Customer>().Select(x => x.Id).SingleAsync();
    }
}
