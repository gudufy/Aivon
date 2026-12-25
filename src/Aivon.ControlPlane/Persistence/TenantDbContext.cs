using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

/// <summary>Allows modules to add tenant-owned entities to the shared tenant model.</summary>
public interface ITenantModelContributor
{
    void Configure(ModelBuilder modelBuilder);
}

/// <summary>Shared business model for Shared and Dedicated SQL Server databases.</summary>
public sealed class TenantDbContext(
    DbContextOptions<TenantDbContext> options,
    Guid tenantId,
    IEnumerable<ITenantModelContributor> modelContributors) : DbContext(options)
{
    private readonly IReadOnlyCollection<ITenantModelContributor> _modelContributors =
        modelContributors?.ToArray() ?? throw new ArgumentNullException(nameof(modelContributors));

    public Guid CurrentTenantId { get; } = tenantId != Guid.Empty
        ? tenantId : throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        foreach (var contributor in _modelContributors)
            contributor.Configure(modelBuilder);

        foreach (var type in modelBuilder.Model.GetEntityTypes()
                     .Where(x => typeof(ITenantOwnedEntity).IsAssignableFrom(x.ClrType)).ToArray())
        {
            var parameter = Expression.Parameter(type.ClrType, "entity");
            var tenant = Expression.Call(typeof(EF), nameof(EF.Property), [typeof(Guid)],
                parameter, Expression.Constant(nameof(ITenantOwnedEntity.TenantId)));
            var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            type.SetQueryFilter(Expression.Lambda(Expression.Equal(tenant, current), parameter));
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAndValidateTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAndValidateTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampAndValidateTenant()
    {
        foreach (var entry in ChangeTracker.Entries<ITenantOwnedEntity>())
        {
            if (entry.State == EntityState.Added)
                entry.Entity.TenantId = CurrentTenantId;
            else if ((entry.State is EntityState.Modified or EntityState.Deleted) &&
                     entry.Entity.TenantId != CurrentTenantId)
                throw new InvalidOperationException("A tenant entity cannot be changed outside the current tenant.");
        }
    }
}
