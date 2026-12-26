using System.Reflection;
using System.Runtime.Loader;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Aivon.Migrations.Tenant;

/// <summary>
/// EF tooling factory. Model contributors are loaded explicitly from assemblies supplied
/// by the migration operator, so generated migrations contain the same module model that
/// is deployed to the tenant databases.
/// </summary>
public sealed class TenantDbContextDesignTimeFactory : IDesignTimeDbContextFactory<TenantDbContext>
{
    public TenantDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("AIVON_TENANT_DATABASE");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set AIVON_TENANT_DATABASE before creating tenant migrations.");

        var tenantIdValue = Environment.GetEnvironmentVariable("AIVON_TENANT_ID");
        if (!Guid.TryParse(tenantIdValue, out var tenantId) || tenantId == Guid.Empty)
            throw new InvalidOperationException("Set AIVON_TENANT_ID to a non-empty Guid for tenant migration design time.");

        var assemblyPaths = (Environment.GetEnvironmentVariable("AIVON_TENANT_MODEL_ASSEMBLIES") ?? string.Empty)
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (assemblyPaths.Length == 0)
            throw new InvalidOperationException(
                "Set AIVON_TENANT_MODEL_ASSEMBLIES to the module assembly paths that contribute tenant entities. " +
                "An empty tenant migration model is not generated implicitly.");

        var contributors = new List<ITenantModelContributor>();
        foreach (var assemblyPath in assemblyPaths)
        {
            var fullPath = Path.GetFullPath(assemblyPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("Tenant model contributor assembly was not found.", fullPath);

            var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(fullPath);
            foreach (var type in GetLoadableTypes(assembly).Where(type =>
                         type is { IsAbstract: false, IsInterface: false } &&
                         typeof(ITenantModelContributor).IsAssignableFrom(type)))
            {
                if (type.GetConstructor(Type.EmptyTypes) is null)
                    throw new InvalidOperationException(
                        $"Tenant model contributor '{type.FullName}' must expose a public parameterless constructor for EF design-time discovery.");

                contributors.Add((ITenantModelContributor)Activator.CreateInstance(type)!);
            }
        }

        if (contributors.Count == 0)
            throw new InvalidOperationException(
                "The configured assemblies did not contain any ITenantModelContributor implementations.");

        var migrationsAssembly = typeof(TenantMigrationAssemblyMarker).Assembly.GetName().Name!;
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly(migrationsAssembly))
            .Options;

        return new TenantDbContext(options, tenantId, contributors);
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }
}
