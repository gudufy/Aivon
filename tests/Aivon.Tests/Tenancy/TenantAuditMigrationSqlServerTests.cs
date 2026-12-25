using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantAuditMigrationSqlServerTests
{
    [Fact]
    public async Task Audit_table_rename_preserves_existing_capability_audit_rows()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var tenantId = Guid.CreateVersion7();
        var auditId = Guid.CreateVersion7();
        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonAuditMigration_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        await using var db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261225111500_AddOutboxLeases");

            var actorId = Guid.CreateVersion7();
            var operationId = Guid.CreateVersion7();
            var correlationId = Guid.CreateVersion7();
            var startedAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            var completedAt = DateTimeOffset.UtcNow;

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.CapabilityAudits
                    (Id, TenantId, CapabilityId, ContractVersion, ActorId, CallerType, CallerId,
                     CorrelationId, OperationId, InputType, InputHash, ResultType, ResultStatus,
                     StartedAt, CompletedAt)
                VALUES
                    ({auditId}, {tenantId}, {"crm.customer.create"}, {1}, {actorId}, {"User"}, {null},
                     {correlationId}, {operationId}, {"CreateCustomerInput"}, {new string('A', 64)},
                     {"CustomerDetail"}, {"Succeeded"}, {startedAt}, {completedAt})
                """);

            await migrator.MigrateAsync();

            var migrated = await db.AuditRecords.AsNoTracking().SingleAsync(x => x.Id == auditId);
            Assert.Equal(tenantId, migrated.TenantId);
            Assert.Equal("crm.customer.create", migrated.CapabilityId);
            Assert.Equal(actorId, migrated.ActorId);
            Assert.Equal(operationId, migrated.OperationId);
            Assert.Equal(completedAt, migrated.CompletedAt);

            Assert.True(await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'AuditDataChanges'")
                .SingleAsync() == 1);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
