using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class ControlMigrationSqlServerTests
{
    [Fact]
    public async Task Initial_control_migration_applies_to_sql_server()
    {
        var connectionString = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            return; // Local unit-test runs may omit SQL Server; CI always supplies it.

        var options = new DbContextOptionsBuilder<ControlDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly("Aivon.Migrations.Control"))
            .Options;

        await using var db = new ControlDbContext(options);
        await db.Database.MigrateAsync();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());

        var tables = await db.Database.SqlQueryRaw<string>(
            "SELECT name AS [Value] FROM sys.tables WHERE is_ms_shipped = 0")
            .ToListAsync();

        Assert.Contains("__EFMigrationsHistory", tables);
        Assert.Contains("Tenants", tables);
        Assert.Contains("Users", tables);
        Assert.Contains("TenantMemberships", tables);
        Assert.Contains("TenantStorageGroups", tables);
        Assert.Contains("TenantStorageBindings", tables);
        Assert.Contains("StorageMigrationRecords", tables);
        Assert.Contains("PermissionDefinitions", tables);
        Assert.Contains("TenantRoles", tables);
        Assert.Contains("RolePermissions", tables);
        Assert.Contains("TenantMemberRoles", tables);
        Assert.Contains("Roles", tables);
        Assert.Contains("UserClaims", tables);
        Assert.Contains("UserLogins", tables);
        Assert.Contains("UserRoles", tables);
        Assert.Contains("UserTokens", tables);
        Assert.Contains("RoleClaims", tables);
        Assert.Contains("ExternalIdentityProviders", tables);
        Assert.Contains("ExternalUserMappings", tables);

        var runningLeaseIndexCount = await db.Database.SqlQueryRaw<int>(
            """
            SELECT COUNT(*) AS [Value]
            FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.StorageMigrationRecords')
              AND name = N'IX_StorageMigrationRecords_StorageGroupId'
              AND is_unique = 1
              AND filter_definition = N'([Status]=(1))'
            """)
            .SingleAsync();

        Assert.Equal(1, runningLeaseIndexCount);
    }
}
