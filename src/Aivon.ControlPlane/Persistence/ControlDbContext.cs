using Aivon.ControlPlane.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

public sealed class ControlDbContext(DbContextOptions<ControlDbContext> options)
    : IdentityDbContext<UserRecord, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();
    public DbSet<TenantMembershipRecord> TenantMemberships => Set<TenantMembershipRecord>();
    public DbSet<ExternalIdentityProviderRecord> ExternalIdentityProviders => Set<ExternalIdentityProviderRecord>();
    public DbSet<ExternalUserMappingRecord> ExternalUserMappings => Set<ExternalUserMappingRecord>();
    public DbSet<OrganizationRecord> Organizations => Set<OrganizationRecord>();
    public DbSet<OrganizationMemberRecord> OrganizationMembers => Set<OrganizationMemberRecord>();
    public DbSet<OrganizationRelationRecord> OrganizationRelations => Set<OrganizationRelationRecord>();
    public DbSet<SessionRecord> SessionRecords => Set<SessionRecord>();
    public DbSet<LoginAttemptRecord> LoginAttempts => Set<LoginAttemptRecord>();
    public DbSet<SecurityAuditRecord> SecurityAuditRecords => Set<SecurityAuditRecord>();
    public DbSet<TenantStorageGroupRecord> TenantStorageGroups => Set<TenantStorageGroupRecord>();
    public DbSet<TenantStorageRecord> TenantStorageBindings => Set<TenantStorageRecord>();
    public DbSet<StorageMigrationRecord> StorageMigrationRecords => Set<StorageMigrationRecord>();
    public DbSet<PermissionDefinitionRecord> PermissionDefinitions => Set<PermissionDefinitionRecord>();
    public DbSet<TenantRoleRecord> TenantRoles => Set<TenantRoleRecord>();
    public DbSet<RolePermissionRecord> RolePermissions => Set<RolePermissionRecord>();
    public DbSet<TenantMemberRoleRecord> TenantMemberRoles => Set<TenantMemberRoleRecord>();
    public DbSet<DataScopeDefinitionRecord> DataScopeDefinitions => Set<DataScopeDefinitionRecord>();
    public DbSet<FieldPermissionDefinitionRecord> FieldPermissionDefinitions => Set<FieldPermissionDefinitionRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<TenantRecord>(e =>
        {
            e.ToTable("Tenants"); e.HasKey(x => x.Id);
            e.Property(x => x.Key).HasMaxLength(80).IsRequired();
            e.HasIndex(x => x.Key).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasOne(x => x.Storage).WithOne(x => x.Tenant)
                .HasForeignKey<TenantStorageRecord>(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<UserRecord>(e =>
        {
            e.ToTable("Users");
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.IsActive).HasDefaultValue(true);
            e.HasIndex(x => x.IsActive);
        });
        modelBuilder.Entity<IdentityRole<Guid>>().ToTable("Roles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("UserRoles");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("RoleClaims");
        modelBuilder.Entity<TenantMembershipRecord>(e =>
        {
            e.ToTable("TenantMemberships"); e.HasKey(x => new { x.TenantId, x.UserId });
            e.Property(x => x.Status).HasConversion<int>().HasDefaultValue(TenantMembershipStatus.Active);
            e.HasOne(x => x.Tenant).WithMany(x => x.Memberships).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany(x => x.Memberships).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.IsActive, x.Status });
        });
        modelBuilder.Entity<ExternalIdentityProviderRecord>(e =>
        {
            e.ToTable("ExternalIdentityProviders"); e.HasKey(x => x.Id);
            e.Property(x => x.Scheme).HasMaxLength(100).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.Authority).HasMaxLength(500);
            e.Property(x => x.ClientId).HasMaxLength(300);
            e.HasIndex(x => x.Scheme).IsUnique();
        });
        modelBuilder.Entity<ExternalUserMappingRecord>(e =>
        {
            e.ToTable("ExternalUserMappings"); e.HasKey(x => x.Id);
            e.Property(x => x.Subject).HasMaxLength(300).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new { x.ProviderId, x.Subject }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ProviderId }).IsUnique();
            e.HasOne(x => x.Provider).WithMany(x => x.UserMappings)
                .HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany(x => x.ExternalMappings)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrganizationRecord>(e =>
        {
            e.ToTable("Organizations", table =>
                table.HasCheckConstraint("CK_Organizations_ParentNotSelf", "[ParentId] IS NULL OR [ParentId] <> [Id]"));
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Code).HasMaxLength(80).IsRequired();
            e.Property(x => x.Status).HasDefaultValue(1);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.ParentId, x.Status });
            e.HasOne(x => x.Tenant).WithMany().HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Parent).WithMany(x => x.Children)
                .HasForeignKey(x => new { x.TenantId, x.ParentId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<OrganizationMemberRecord>(e =>
        {
            e.ToTable("OrganizationMembers");
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.Position).HasMaxLength(100);
            e.Property(x => x.Status).HasDefaultValue(1);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new { x.TenantId, x.OrganizationId, x.UserId })
                .IsUnique().HasFilter("[Status] = 1");
            e.HasIndex(x => new { x.TenantId, x.UserId, x.Status });
            e.HasIndex(x => new { x.TenantId, x.UserId })
                .IsUnique().HasFilter("[IsPrimary] = 1 AND [Status] = 1");
            e.HasOne(x => x.Organization).WithMany(x => x.Members)
                .HasForeignKey(x => new { x.TenantId, x.OrganizationId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Membership).WithMany()
                .HasForeignKey(x => new { x.TenantId, x.UserId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<OrganizationRelationRecord>(e =>
        {
            e.ToTable("OrganizationRelations", table =>
                table.HasCheckConstraint("CK_OrganizationRelations_Depth", "[Depth] >= 0"));
            e.HasKey(x => new { x.TenantId, x.AncestorId, x.DescendantId });
            e.HasIndex(x => new { x.TenantId, x.DescendantId, x.Depth });
            e.HasOne<OrganizationRecord>().WithMany()
                .HasForeignKey(x => new { x.TenantId, x.AncestorId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne<OrganizationRecord>().WithMany()
                .HasForeignKey(x => new { x.TenantId, x.DescendantId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<SessionRecord>(e =>
        {
            e.ToTable("SessionRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.SecurityStamp).HasMaxLength(128).IsRequired();
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.LastSeenAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.UserId, x.RevokedAt, x.ExpiresAt });
            e.HasIndex(x => new { x.TenantId, x.UserId });
            e.HasOne(x => x.User).WithMany(x => x.Sessions)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LoginAttemptRecord>(e =>
        {
            e.ToTable("LoginAttempts");
            e.HasKey(x => x.Id);
            e.Property(x => x.UserName).HasMaxLength(256).IsRequired();
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.Property(x => x.FailureCode).HasMaxLength(80);
            e.Property(x => x.OccurredAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new { x.UserName, x.OccurredAt });
            e.HasIndex(x => new { x.IpAddress, x.OccurredAt });
            e.HasOne<UserRecord>().WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<SecurityAuditRecord>(e =>
        {
            e.ToTable("SecurityAuditRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.EventType).HasMaxLength(120).IsRequired();
            e.Property(x => x.ResourceType).HasMaxLength(120);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.Property(x => x.DetailsJson).HasColumnType("nvarchar(max)");
            e.Property(x => x.OccurredAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new { x.UserId, x.OccurredAt });
            e.HasIndex(x => new { x.TenantId, x.OccurredAt });
        });
        modelBuilder.Entity<TenantStorageGroupRecord>(e =>
        {
            e.ToTable("TenantStorageGroups"); e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Provider).HasMaxLength(40).IsRequired();
            e.Property(x => x.SecretReference).HasMaxLength(300).IsRequired();
        });
        modelBuilder.Entity<TenantStorageRecord>(e =>
        {
            e.ToTable("TenantStorageBindings"); e.HasKey(x => x.TenantId);
            e.Property(x => x.BindingVersion).IsRequired(); e.Property(x => x.Status).IsRequired();
            e.HasOne(x => x.StorageGroup).WithMany(x => x.Bindings)
                .HasForeignKey(x => x.StorageGroupId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PermissionDefinitionRecord>(e =>
        {
            e.ToTable("PermissionDefinitions"); e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(160).IsRequired();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.ModuleId).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.ModuleId, x.IsEnabled });
        });
        modelBuilder.Entity<TenantRoleRecord>(e =>
        {
            e.ToTable("TenantRoles"); e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.Code).HasMaxLength(80).IsRequired();
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.IsActive });
            e.HasOne<TenantRecord>().WithMany().HasForeignKey(x => x.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<RolePermissionRecord>(e =>
        {
            e.ToTable("RolePermissions");
            e.HasKey(x => new { x.TenantId, x.RoleId, x.PermissionId });
            e.HasOne(x => x.Role).WithMany(x => x.Permissions)
                .HasForeignKey(x => new { x.TenantId, x.RoleId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permission).WithMany(x => x.RolePermissions)
                .HasForeignKey(x => x.PermissionId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.PermissionId);
        });
        modelBuilder.Entity<FieldPermissionDefinitionRecord>(e =>
        {
            e.ToTable("FieldPermissionDefinitions", table =>
                table.HasCheckConstraint("CK_FieldPermissionDefinitions_Access",
                    "[CanRead] = 1 OR [CanWrite] = 1"));
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.EntityId).HasMaxLength(160).IsRequired();
            e.Property(x => x.FieldName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new { x.TenantId, x.RoleId, x.EntityId, x.FieldName }).IsUnique();
            e.HasOne(x => x.Role).WithMany()
                .HasForeignKey(x => new { x.TenantId, x.RoleId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<DataScopeDefinitionRecord>(e =>
        {
            e.ToTable("DataScopeDefinitions", table =>
                table.HasCheckConstraint("CK_DataScopeDefinitions_Scope",
                    "([ScopeType] IN (N'Self', N'Assigned', N'Tenant') AND [ScopeId] IS NULL) OR " +
                    "([ScopeType] IN (N'Organization', N'OrganizationTree') AND [ScopeId] IS NOT NULL)"));
            e.HasKey(x => x.Id);
            e.HasAlternateKey(x => new { x.TenantId, x.Id });
            e.Property(x => x.ResourceType).HasMaxLength(160).IsRequired();
            e.Property(x => x.PermissionCode).HasMaxLength(160).IsRequired();
            e.Property(x => x.ScopeType).HasMaxLength(40).IsRequired();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasIndex(x => new
                { x.TenantId, x.RoleId, x.ResourceType, x.PermissionCode, x.ScopeType, x.ScopeId })
                .IsUnique().HasFilter(null);
            e.HasOne(x => x.Role).WithMany()
                .HasForeignKey(x => new { x.TenantId, x.RoleId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TenantMemberRoleRecord>(e =>
        {
            e.ToTable("TenantMemberRoles", table =>
            {
                table.HasCheckConstraint("CK_TenantMemberRoles_ValidRange",
                    "[ValidFrom] IS NULL OR [ValidTo] IS NULL OR [ValidTo] > [ValidFrom]");
                table.HasCheckConstraint("CK_TenantMemberRoles_Scope",
                    "([ScopeType] = N'Tenant' AND [ScopeId] IS NULL) OR ([ScopeType] = N'Organization' AND [ScopeId] IS NOT NULL)");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.ScopeType).HasMaxLength(40).IsRequired();
            e.Property(x => x.Status).IsRequired();
            e.HasOne(x => x.Membership).WithMany()
                .HasForeignKey(x => new { x.TenantId, x.UserId })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Role).WithMany(x => x.Assignments)
                .HasForeignKey(x => new { x.TenantId, x.RoleId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.TenantId, x.UserId, x.Status });
            e.HasIndex(x => new { x.TenantId, x.RoleId, x.Status });
            e.HasIndex(x => new { x.TenantId, x.ScopeType, x.ScopeId });
            e.HasIndex(x => new { x.TenantId, x.UserId, x.RoleId, x.ScopeType, x.ScopeId })
                .IsUnique().HasFilter("[Status] = 1");
        });
        modelBuilder.Entity<StorageMigrationRecord>(e =>
        {
            e.ToTable("StorageMigrationRecords");
            e.HasKey(x => x.Id);
            e.Property(x => x.FromVersion).HasMaxLength(100).IsRequired();
            e.Property(x => x.ToVersion).HasMaxLength(100).IsRequired();
            e.Property(x => x.Status).HasConversion<int>().IsRequired().IsConcurrencyToken();
            e.Property(x => x.ErrorMessage).HasMaxLength(4000);
            e.Property(x => x.Operator).HasMaxLength(200).IsRequired();
            e.Property(x => x.ModuleId).HasMaxLength(128);
            e.Property(x => x.PluginId).HasMaxLength(128);
            e.Property(x => x.ArtifactHash).HasMaxLength(128);
            e.Property(x => x.WorkerId).IsConcurrencyToken();
            e.Property(x => x.Attempt).IsRequired();
            e.HasOne(x => x.StorageGroup).WithMany(x => x.MigrationRecords)
                .HasForeignKey(x => x.StorageGroupId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<TenantRecord>().WithMany()
                .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.StorageGroupId, x.LeaseExpiresAt });
            e.HasIndex(x => new { x.StorageGroupId, x.StartedAt });
            // A filtered unique index is the cross-process lease: only one Running
            // migration attempt may exist for a StorageGroup at a time.
            e.HasIndex(x => x.StorageGroupId).IsUnique().HasFilter("[Status] = 1");
        });
    }
}
