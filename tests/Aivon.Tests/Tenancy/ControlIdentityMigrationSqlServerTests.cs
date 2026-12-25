using Aivon.ControlPlane.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class ControlIdentityMigrationSqlServerTests
{
    [Fact]
    public async Task Identity_migration_preserves_legacy_subjects_as_external_user_mappings()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var userId = Guid.CreateVersion7();
        var legacySubject = $"legacy-subject-{Guid.CreateVersion7():N}";
        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonIdentityMigration_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<ControlDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Control"))
            .Options;

        await using var db = new ControlDbContext(options);
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261225103927_AddTenantRoleIntegrityConstraints");

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.Users (Id, Subject, DisplayName, IsActive)
                VALUES ({userId}, {legacySubject}, {"Legacy user"}, {true})
                """);

            await migrator.MigrateAsync();

            var mapping = await db.ExternalUserMappings
                .Include(x => x.Provider)
                .SingleAsync(x => x.UserId == userId);
            Assert.Equal(legacySubject, mapping.Subject);
            Assert.Equal("legacy-subject", mapping.Provider.Scheme);
            Assert.Equal("Legacy external identity", mapping.Provider.DisplayName);

            var subjectColumnCount = await db.Database.SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS [Value]
                FROM sys.columns
                WHERE object_id = OBJECT_ID(N'dbo.Users') AND name = N'Subject'
                """).SingleAsync();
            Assert.Equal(0, subjectColumnCount);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
