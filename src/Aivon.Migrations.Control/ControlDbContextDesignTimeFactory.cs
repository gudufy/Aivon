using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aivon.Migrations.Control;

/// <summary>
/// EF tooling factory. The connection string is supplied only by the migration operator
/// through AIVON_CONTROL_DATABASE; it is never persisted in source control.
/// </summary>
public sealed class ControlDbContextDesignTimeFactory : IDesignTimeDbContextFactory<ControlDbContext>
{
    public ControlDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("AIVON_CONTROL_DATABASE");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "Set AIVON_CONTROL_DATABASE before creating or inspecting ControlDbContext migrations.");

        var migrationsAssembly = typeof(ControlMigrationAssemblyMarker).Assembly.GetName().Name!;
        var options = new DbContextOptionsBuilder<ControlDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly))
            .Options;
        return new ControlDbContext(options);
    }
}
