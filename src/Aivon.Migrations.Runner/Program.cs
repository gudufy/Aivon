using Aivon.ControlPlane;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm;
using Aivon.Migrations.Control;
using Aivon.Migrations.Tenant;
using Aivon.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

// Force both migration assemblies to load before EF resolves its MigrationsAssembly service.
_ = typeof(ControlMigrationAssemblyMarker).Assembly;
_ = typeof(TenantMigrationAssemblyMarker).Assembly;

var command = MigrationCommand.Parse(args);
var controlConnection = Environment.GetEnvironmentVariable("AIVON_CONTROL_DATABASE");
if (string.IsNullOrWhiteSpace(controlConnection))
    throw new InvalidOperationException("Set AIVON_CONTROL_DATABASE to the Platform Control Database connection string.");

var builder = Host.CreateApplicationBuilder([]);
builder.Services.AddAivonControlPlane(controlConnection);
builder.Services.AddAivon(modules => modules.AddModule<CrmModule>());
builder.Services.AddAivonTenantDatabaseMigrationExecution();

using var host = builder.Build();
await host.StartAsync();

try
{
    await using var scope = host.Services.CreateAsyncScope();
    var controlDb = scope.ServiceProvider.GetRequiredService<ControlDbContext>();

    if (!controlDb.Database.GetMigrations().Any())
        throw new InvalidOperationException(
            "No Control Database migrations were found. Generate and review the ControlDbContext initial migration before running this tool.");

    Console.WriteLine("Applying Control Database migrations...");
    await controlDb.Database.MigrateAsync();

    if (command.ControlOnly)
    {
        Console.WriteLine("Control Database migration completed.");
        return;
    }

    if (command.StorageGroupId is Guid storageGroupId)
    {
        var migrator = scope.ServiceProvider.GetRequiredService<ITenantDatabaseMigrator>();
        await migrator.MigrateAsync(storageGroupId, CancellationToken.None);
        Console.WriteLine($"Tenant storage group {storageGroupId} migration completed.");
        return;
    }

    var batchRunner = scope.ServiceProvider.GetRequiredService<ITenantDatabaseMigrationBatchRunner>();
    var results = await batchRunner.MigrateAllAsync(command.MaxConcurrency, CancellationToken.None);
    foreach (var result in results)
    {
        var status = result.Succeeded ? "Succeeded" : "Failed";
        Console.WriteLine($"{result.StorageGroupId}: {status}");
        if (!result.Succeeded && result.ErrorMessage is not null)
            Console.Error.WriteLine(result.ErrorMessage);
    }

    if (results.Any(result => !result.Succeeded))
        Environment.ExitCode = 1;
}
finally
{
    await host.StopAsync();
}

internal sealed record MigrationCommand(bool ControlOnly, Guid? StorageGroupId, int MaxConcurrency)
{
    public static MigrationCommand Parse(string[] args)
    {
        if (args.Length == 1 && args[0] == "--control-only")
            return new MigrationCommand(true, null, 1);

        if (args.Length == 2 && args[0] == "--storage-group" &&
            Guid.TryParse(args[1], out var storageGroupId) && storageGroupId != Guid.Empty)
            return new MigrationCommand(false, storageGroupId, 1);

        if (args.Length is 1 or 3 && args[0] == "--all-tenants")
        {
            var concurrency = 4;
            if (args.Length == 3 &&
                (args[1] != "--max-concurrency" ||
                 !int.TryParse(args[2], out concurrency) || concurrency < 1))
                throw new ArgumentException("--max-concurrency must be a positive integer.");

            return new MigrationCommand(false, null, concurrency);
        }

        throw new ArgumentException(
            "Usage: Aivon.Migrations.Runner --control-only | --storage-group <guid> | --all-tenants [--max-concurrency <n>]");
    }
}
