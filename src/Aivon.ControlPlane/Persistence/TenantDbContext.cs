using Aivon.Abstractions.Auditing;
using Aivon.ControlPlane.Entities;
using System.Text.Json;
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
    private TenantAuditContext? _auditContext;
    private bool _capturingAudit;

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

    public DbSet<AuditRecord> AuditRecords => Set<AuditRecord>();
    public DbSet<AuditDataChangeRecord> AuditDataChanges => Set<AuditDataChangeRecord>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<CapabilityIdempotencyRecord> CapabilityIdempotencyRecords => Set<CapabilityIdempotencyRecord>();
    public DbSet<CapabilityApprovalRequest> CapabilityApprovalRequests => Set<CapabilityApprovalRequest>();
    public DbSet<CapabilityApprovalAction> CapabilityApprovalActions => Set<CapabilityApprovalAction>();
    public DbSet<FormInstance> FormInstances => Set<FormInstance>();
    public DbSet<AIConversation> AIConversations => Set<AIConversation>();
    public DbSet<AIConversationMessage> AIConversationMessages => Set<AIConversationMessage>();
    public DbSet<AIAgentSession> AIAgentSessions => Set<AIAgentSession>();
    public DbSet<AIAgentContextSnapshot> AIAgentContextSnapshots => Set<AIAgentContextSnapshot>();
    public DbSet<AIAgentRun> AIAgentRuns => Set<AIAgentRun>();
    public DbSet<AIAgentRunLock> AIAgentRunLocks => Set<AIAgentRunLock>();
    public DbSet<AIAgentRunEvent> AIAgentRunEvents => Set<AIAgentRunEvent>();
    public DbSet<AIAgentRunUsage> AIAgentRunUsages => Set<AIAgentRunUsage>();
    public DbSet<AIAgentToolCall> AIAgentToolCalls => Set<AIAgentToolCall>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<AuditRecord>(e =>
        {
            e.ToTable("AuditRecords"); e.HasKey(x => x.Id);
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
        modelBuilder.Entity<AuditDataChangeRecord>(e =>
        {
            e.ToTable("AuditDataChanges"); e.HasKey(x => x.Id);
            e.Property(x => x.EntityType).HasMaxLength(300).IsRequired();
            e.Property(x => x.Operation).HasMaxLength(40).IsRequired();
            e.Property(x => x.ChangedFieldsJson).IsRequired();
            e.Property(x => x.CapabilityId).HasMaxLength(160).IsRequired();
            e.Property(x => x.CallerType).HasMaxLength(40).IsRequired();
            e.HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId, x.OccurredAt });
            e.HasIndex(x => new { x.TenantId, x.OperationId });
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
        modelBuilder.Entity<CapabilityApprovalRequest>(e =>
        {
            e.ToTable("CapabilityApprovalRequests"); e.HasKey(x => x.Id);
            e.Property(x => x.CapabilityId).HasMaxLength(160).IsRequired();
            e.Property(x => x.ParametersHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.IdempotencyKey).HasMaxLength(200).UseCollation("Latin1_General_100_BIN2").IsRequired();
            e.Property(x => x.ApprovalPermission).HasMaxLength(200).IsRequired();
            e.Property(x => x.Status).HasConversion<int>().IsRequired();
            e.HasIndex(x => new { x.TenantId, x.OperationId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CapabilityId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Status, x.ExpiresAt });
            e.HasMany(x => x.Actions).WithOne(x => x.Approval)
                .HasForeignKey(x => x.ApprovalId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CapabilityApprovalAction>(e =>
        {
            e.ToTable("CapabilityApprovalActions"); e.HasKey(x => x.Id);
            e.Property(x => x.ActionType).HasMaxLength(40).IsRequired();
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.HasIndex(x => new { x.TenantId, x.ApprovalId, x.OccurredAt });
        });
        modelBuilder.Entity<FormInstance>(e =>
        {
            e.ToTable("FormInstances");
            e.HasKey(x => x.Id);
            e.Property(x => x.FormDefinitionId).HasMaxLength(200).IsRequired();
            e.Property(x => x.FormVersion).IsRequired();
            e.Property(x => x.OwnerUserId).IsRequired();
            e.Property(x => x.Status).HasConversion<int>().IsRequired();
            e.Property(x => x.FormDataJson).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(x => x.DataVersion).IsRequired();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.OwnerUserId, x.Status, x.UpdatedAt });
            e.HasIndex(x => new { x.TenantId, x.ExpiresAt });
            e.HasIndex(x => new { x.TenantId, x.FormDefinitionId, x.FormVersion });
        });
        modelBuilder.Entity<AIConversation>(e =>
        {
            e.ToTable("AIConversations");
            e.HasKey(x => x.Id);
            e.Property(x => x.AgentId).HasMaxLength(160).IsRequired();
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Status).HasConversion<int>().IsRequired();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.OwnerUserId, x.UpdatedAt });
            e.HasIndex(x => new { x.TenantId, x.AgentId, x.Status });
        });

        modelBuilder.Entity<AIConversationMessage>(e =>
        {
            e.ToTable("AIConversationMessages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Role).HasConversion<int>().IsRequired();
            e.Property(x => x.ContentType).HasConversion<int>().IsRequired();
            e.Property(x => x.Content).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(x => x.MetadataJson).HasColumnType("nvarchar(max)");
            e.HasIndex(x => new { x.TenantId, x.ConversationId, x.Sequence }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.TurnId });
        });

        modelBuilder.Entity<AIAgentSession>(e =>
        {
            e.ToTable("AIAgentSessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.AgentId).HasMaxLength(160).IsRequired();
            e.Property(x => x.AgentVersion).HasMaxLength(40).IsRequired();
            e.Property(x => x.ModelKey).HasMaxLength(120).IsRequired();
            e.Property(x => x.AgentSessionId).HasMaxLength(200);
            e.Property(x => x.SessionStateJson).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.ConversationId, x.AgentId, x.AgentVersion }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.LastAgentRunId });
        });

        modelBuilder.Entity<AIAgentContextSnapshot>(e =>
        {
            e.ToTable("AIAgentContextSnapshots");
            e.HasKey(x => x.Id);
            e.Property(x => x.ConversationSummaryProtected).HasColumnType("nvarchar(max)");
            e.Property(x => x.CurrentTaskContextProtected).HasColumnType("nvarchar(max)");
            e.Property(x => x.LastSummarizedSequence).HasDefaultValue(0L);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.ConversationId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.UpdatedAt });
            e.HasOne(x => x.Conversation).WithOne()
                .HasForeignKey<AIAgentContextSnapshot>(x => new { x.TenantId, x.ConversationId })
                .HasPrincipalKey<AIConversation>(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AIAgentRun>(e =>
        {
            e.ToTable("AIAgentRuns");
            e.HasKey(x => x.Id);
            e.Property(x => x.AgentId).HasMaxLength(160).IsRequired();
            e.Property(x => x.AgentVersion).HasMaxLength(40).IsRequired();
            e.Property(x => x.ModelKey).HasMaxLength(120).IsRequired();
            e.Property(x => x.Status).HasConversion<int>().IsRequired();
            e.Property(x => x.RetryCount).HasDefaultValue(0);
            e.Property(x => x.CurrentStep).HasMaxLength(160);
            e.Property(x => x.ErrorCode).HasMaxLength(100);
            e.Property(x => x.ErrorMessage).HasMaxLength(2000);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.ConversationId, x.CreatedAt });
            e.HasIndex(x => new { x.TenantId, x.Status, x.NextAttemptAt, x.CreatedAt });
            e.HasIndex(x => new { x.TenantId, x.WorkflowRunId });
        });

        modelBuilder.Entity<AIAgentRunLock>(e =>
        {
            e.ToTable("AIAgentRunLocks");
            e.HasKey(x => x.Id);
            e.Property(x => x.LeaseOwner).HasMaxLength(200);
            e.Property(x => x.Generation).IsConcurrencyToken();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.AgentRun).WithOne()
                .HasForeignKey<AIAgentRunLock>(x => x.AgentRunId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.TenantId, x.AgentRunId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.LeaseOwner, x.LeaseExpiresAt });
        });

        modelBuilder.Entity<AIAgentRunEvent>(e =>
        {
            e.ToTable("AIAgentRunEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.EventType).HasMaxLength(100).IsRequired();
            e.Property(x => x.PayloadJson).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(x => x.EventSource).HasMaxLength(120);
            e.Property(x => x.DeduplicationKey).HasMaxLength(200).UseCollation("Latin1_General_100_BIN2");
            e.Property(x => x.PayloadHash).HasMaxLength(64);
            e.HasIndex(x => new { x.TenantId, x.AgentRunId, x.Sequence }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.EventSource, x.DeduplicationKey })
                .IsUnique()
                .HasFilter("[EventSource] IS NOT NULL AND [DeduplicationKey] IS NOT NULL");
        });

        modelBuilder.Entity<AIAgentRunUsage>(e =>
        {
            e.ToTable("AIAgentRunUsages");
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.ModelKey).HasMaxLength(120).IsRequired();
            e.Property(x => x.ProviderModelId).HasMaxLength(200);
            e.Property(x => x.AdditionalCountsJson).HasColumnType("nvarchar(max)");
            e.HasIndex(x => new { x.TenantId, x.AgentRunId, x.Sequence }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.ModelKey, x.CreatedAt });
        });

        modelBuilder.Entity<AIAgentToolCall>(e =>
        {
            e.ToTable("AIAgentToolCalls");
            e.HasKey(x => x.Id);
            e.Property(x => x.ToolCallId).HasMaxLength(200).IsRequired();
            e.Property(x => x.CapabilityId).HasMaxLength(160).IsRequired();
            e.Property(x => x.Status).HasConversion<int>().IsRequired();
            e.Property(x => x.InputJson).HasColumnType("nvarchar(max)").IsRequired();
            e.Property(x => x.ResultJson).HasColumnType("nvarchar(max)");
            e.Property(x => x.IdempotencyKey).HasMaxLength(200);
            e.Property(x => x.ErrorCode).HasMaxLength(100);
            e.Property(x => x.ErrorMessage).HasMaxLength(2000);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.TenantId, x.AgentRunId, x.ToolCallId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.CapabilityId, x.StartedAt });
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

    internal void SetAuditContext(TenantAuditContext auditContext)
    {
        ArgumentNullException.ThrowIfNull(auditContext);
        if (auditContext.TenantId != CurrentTenantId)
            throw new InvalidOperationException("Audit context tenant does not match the current tenant database.");
        _auditContext = auditContext;
    }

    internal void ClearAuditContext() => _auditContext = null;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CaptureAuditDataChanges();
        StampAndValidateTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CaptureAuditDataChanges();
        StampAndValidateTenant();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void CaptureAuditDataChanges()
    {
        if (_auditContext is null || _capturingAudit)
            return;

        _capturingAudit = true;
        try
        {
            var entries = ChangeTracker.Entries<ITenantOwnedEntity>()
                .Where(x => x.Entity is not IAuditExcludedEntity &&
                            x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .ToArray();

            foreach (var entry in entries)
            {
                var operation = entry.State switch
                {
                    EntityState.Added => "Created",
                    EntityState.Modified => "Updated",
                    EntityState.Deleted => "Deleted",
                    _ => null
                };
                if (operation is null)
                    continue;

                var fields = entry.Properties
                    .Where(property => property.Metadata.Name is not nameof(ITenantIdentifiedEntity.Id)
                        and not nameof(ITenantOwnedEntity.TenantId)
                        and not nameof(ITenantRowVersionedEntity.RowVersion))
                    .Where(property => entry.State != EntityState.Modified || property.IsModified)
                    .Select(property =>
                    {
                        var sensitive = property.Metadata.PropertyInfo?
                            .IsDefined(typeof(AuditSensitiveAttribute), inherit: true) == true;
                        object? before = entry.State == EntityState.Added ? null : property.OriginalValue;
                        object? after = entry.State == EntityState.Deleted ? null : property.CurrentValue;
                        return new
                        {
                            Field = property.Metadata.Name,
                            Before = sensitive ? null : before,
                            After = sensitive ? null : after,
                            Redacted = sensitive
                        };
                    })
                    .ToArray();

                if (fields.Length == 0)
                    continue;

                var entityId = entry.Entity is ITenantIdentifiedEntity identified
                    ? identified.Id : Guid.Empty;

                AuditDataChanges.Add(new AuditDataChangeRecord
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = CurrentTenantId,
                    EntityType = entry.Metadata.ClrType.FullName ?? entry.Metadata.ClrType.Name,
                    EntityId = entityId,
                    Operation = operation,
                    ChangedFieldsJson = JsonSerializer.Serialize(fields),
                    ActorId = _auditContext.ActorId,
                    CapabilityId = _auditContext.CapabilityId,
                    OperationId = _auditContext.OperationId,
                    CorrelationId = _auditContext.CorrelationId,
                    CallerType = _auditContext.CallerType,
                    OccurredAt = _auditContext.OccurredAt
                });
            }
        }
        finally
        {
            _capturingAudit = false;
        }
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
