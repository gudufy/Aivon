using Microsoft.EntityFrameworkCore;
namespace Aivon.ControlPlane.Persistence;
/// <summary>One tenant DbContext per DI scope so commands share a transaction boundary.</summary>
internal sealed class TenantDbContextFactory(
    ITenantStorageResolver storageResolver,
    ITenantConnectionStringResolver connectionStrings,
    IEnumerable<ITenantModelContributor> modelContributors) : ITenantDbContextFactory, IAsyncDisposable
{
    private TenantDbContext? _context;
    private Guid? _tenantId;

    public async Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (_context is not null)
        {
            if (_tenantId != tenantId) throw new InvalidOperationException("A tenant DI scope cannot access more than one tenant database.");
            return _context;
        }
        var binding = await storageResolver.ResolveAsync(tenantId, cancellationToken);
        if (binding.TenantId != tenantId) throw new InvalidOperationException("Storage binding tenant mismatch.");
        if (!string.Equals(binding.Provider, "SqlServer", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Database provider '{binding.Provider}' is not supported.");
        if (binding.StorageGroupId == Guid.Empty || binding.BindingVersion < 1 || string.IsNullOrWhiteSpace(binding.SecretReference))
            throw new InvalidOperationException("Tenant storage binding is incomplete.");
        var connectionString = await connectionStrings.ResolveAsync(binding.SecretReference, cancellationToken);
        if (string.IsNullOrWhiteSpace(connectionString)) throw new InvalidOperationException("Tenant database connection string is empty.");
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connectionString, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant")).Options;
        _tenantId = tenantId;
        _context = new TenantDbContext(options, tenantId, modelContributors);
        return _context;
    }

    public async ValueTask DisposeAsync()
    {
        if (_context is not null) { await _context.DisposeAsync(); _context = null; _tenantId = null; }
    }
}
