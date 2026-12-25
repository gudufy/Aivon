using Aivon.ControlPlane.Entities;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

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

    internal string ModelContributorCacheKey => string.Join("|",
        _modelContributors.Select(x => x.GetType().AssemblyQualifiedName)
            .OrderBy(x => x, StringComparer.Ordinal));

    public Guid CurrentTenantId { get; } = tenantId != Guid.Empty
        ? tenantId : throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.ReplaceService<IModelCacheKeyFactory, TenantModelCacheKeyFactory>();
    }

    public DbSet<CapabilityAuditRecord> CapabilityAudits => Set<CapabilityAuditRecord>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<CapabilityIdempotencyRecord> CapabilityIdempotencyRecords => Set<CapabilityIdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<CapabilityAuditRecord>(e =>
        {
            e.ToTable("CapabilityAudits"); e.HasKey(x => x.Id);
            e.Property(x => x.CapabilityId).HasMaxLength(160).IsRequired();
            e.Property(x => x.CallerType).HasMaxLength(40).IsRequired();
            e.Property(x => x.CallerId).HasMaxLength(200);
            e.Property(x => x.InputType).HasMaxLength(300).IsRequired();
            e.Property(x => x.InputHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.ResultType).HasMaxLength(300).IsRequired();
            e.Property(x => x.ResultStatus).HasMaxLength(40).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.OperationId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CapabilityId, x.CompletedAt });
            e.HasIndex(x => new { x.TenantId, x.ActorId, x.CompletedAt });
        });
        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("OutboxMessages"); e.HasKey(x => x.Id);
            e.Property(x => x.EventType).HasMaxLength(200).IsRequired();
            e.Property(x => x.PayloadJson).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(2000);
            e.HasIndex(x => new { x.TenantId, x.ProcessedAt, x.NextAttemptAt, x.LeaseExpiresAt, x.OccurredAt });
        });
        modelBuilder.Entity<CapabilityIdempotencyRecord>(e =>
        {
            e.ToTable("CapabilityIdempotencyRecords"); e.HasKey(x => x.Id);
            e.Property(x => x.CapabilityId).HasMaxLength(160).IsRequired();
            e.Property(x => x.IdempotencyKey).HasMaxLength(200).UseCollation("Latin1_General_100_BIN2").IsRequired();
            e.Property(x => x.InputHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Status).HasConversion<int>().IsRequired();
            e.Property(x => x.ResultJson).IsRequired();
            e.Property(x => x.ResultType).HasMaxLength(300).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.CapabilityId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Status, x.StartedAt });
        });
        foreach (var contributor in _modelContributors)
            contributor.Configure(modelBuilder);

        var tenantTypes = modelBuilder.Model.GetEntityTypes()
            .Where(x => typeof(ITenantOwnedEntity).IsAssignableFrom(x.ClrType)).ToArray();

        foreach (var type in tenantTypes)
        {
            var parameter = Expression.Parameter(type.ClrType, "entity");
            var tenant = Expression.Call(typeof(EF), nameof(EF.Property), [typeof(Guid)],
                parameter, Expression.Constant(nameof(ITenantOwnedEntity.TenantId)));
            var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            type.SetQueryFilter(Expression.Lambda(Expression.Equal(tenant, current), parameter));

            if (typeof(ITenantRowVersionedEntity).IsAssignableFrom(type.ClrType))
                modelBuilder.Entity(type.ClrType).Property(nameof(ITenantRowVersionedEntity.RowVersion)).IsRowVersion();

            if (!typeof(ITenantIdentifiedEntity).IsAssignableFrom(type.ClrType))
                continue;

            var tenantIdProperty = type.FindProperty(nameof(ITenantOwnedEntity.TenantId))
                ?? throw new InvalidOperationException($"Tenant entity '{type.ClrType.Name}' must map TenantId.");
            var idProperty = type.FindProperty(nameof(ITenantIdentifiedEntity.Id))
                ?? throw new InvalidOperationException($"Tenant entity '{type.ClrType.Name}' must map Id.");
            if (idProperty.ClrType != typeof(Guid) || tenantIdProperty.ClrType != typeof(Guid))
                throw new InvalidOperationException($"Tenant entity '{type.ClrType.Name}' must use Guid for Id and TenantId.");

            if (type.FindKey([tenantIdProperty, idProperty]) is null)
                type.AddKey([tenantIdProperty, idProperty]);
        }

        ConfigureTenantForeignKeys(modelBuilder);
        ValidateTenantUniqueIndexes(modelBuilder.Model);
    }

    private static void ConfigureTenantForeignKeys(ModelBuilder modelBuilder)
    {
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes()
                     .SelectMany(x => x.GetForeignKeys()).ToArray())
        {
            if (!typeof(ITenantOwnedEntity).IsAssignableFrom(foreignKey.DeclaringEntityType.ClrType) ||
                !typeof(ITenantIdentifiedEntity).IsAssignableFrom(foreignKey.PrincipalEntityType.ClrType))
                continue;

            var principal = foreignKey.PrincipalEntityType;
            var primaryKey = principal.FindPrimaryKey();
            if (primaryKey is null || primaryKey.Properties.Count != 1 ||
                primaryKey.Properties[0].Name != nameof(ITenantIdentifiedEntity.Id))
                throw new InvalidOperationException(
                    $"Tenant relationship from '{foreignKey.DeclaringEntityType.ClrType.Name}' must target a single Guid Id key.");

            var principalTenantId = principal.FindProperty(nameof(ITenantOwnedEntity.TenantId))!;
            var principalId = principal.FindProperty(nameof(ITenantIdentifiedEntity.Id))!;
            var alternateKey = principal.FindKey([principalTenantId, principalId])
                ?? throw new InvalidOperationException("Tenant alternate key was not created.");

            var dependentTenantId = foreignKey.DeclaringEntityType.FindProperty(nameof(ITenantOwnedEntity.TenantId))
                ?? throw new InvalidOperationException("Tenant dependent is missing TenantId.");
            var dependentProperties = new[] { dependentTenantId }.Concat(foreignKey.Properties).ToArray();
            foreignKey.SetProperties(dependentProperties, alternateKey);
        }
    }

    private static void ValidateTenantUniqueIndexes(IMutableModel model)
    {
        foreach (var entityType in model.GetEntityTypes()
                     .Where(x => typeof(ITenantOwnedEntity).IsAssignableFrom(x.ClrType)))
        {
            foreach (var index in entityType.GetIndexes().Where(x => x.IsUnique))
            {
                if (index.Properties.Count == 0 ||
                    index.Properties[0].Name != nameof(ITenantOwnedEntity.TenantId))
                {
                    throw new InvalidOperationException(
                        $"Unique index '{entityType.ClrType.Name}.{string.Join("_", index.Properties.Select(x => x.Name))}' " +
                        "must include TenantId as its first column.");
                }
            }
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

/// <summary>
/// Includes module model contributors in EF Core's model cache key. TenantDbContext's model
/// is composed dynamically, so caching by context type alone can reuse an incomplete model
/// when a different tenant module set is used by another context instance.
/// </summary>
public sealed class TenantModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        if (context is TenantDbContext tenantContext)
            return new TenantModelCacheKey(context.GetType(), tenantContext.ModelContributorCacheKey, designTime);

        return new TenantModelCacheKey(context.GetType(), string.Empty, designTime);
    }

    private sealed record TenantModelCacheKey(Type ContextType, string Contributors, bool DesignTime);
}
