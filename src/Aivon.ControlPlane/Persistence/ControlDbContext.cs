using Aivon.ControlPlane.Entities;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

public sealed class ControlDbContext(DbContextOptions<ControlDbContext> options) : DbContext(options)
{
    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();
    public DbSet<UserRecord> Users => Set<UserRecord>();
    public DbSet<TenantMembershipRecord> TenantMemberships => Set<TenantMembershipRecord>();
    public DbSet<TenantStorageGroupRecord> TenantStorageGroups => Set<TenantStorageGroupRecord>();
    public DbSet<TenantStorageRecord> TenantStorageBindings => Set<TenantStorageRecord>();
    public DbSet<StorageMigrationRecord> StorageMigrationRecords => Set<StorageMigrationRecord>();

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
            e.ToTable("Users"); e.HasKey(x => x.Id);
            e.Property(x => x.Subject).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.Subject).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
        });
        modelBuilder.Entity<TenantMembershipRecord>(e =>
        {
            e.ToTable("TenantMemberships"); e.HasKey(x => new { x.TenantId, x.UserId });
            e.Property(x => x.Role).HasMaxLength(80).IsRequired();
            e.HasOne(x => x.Tenant).WithMany(x => x.Memberships).HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany(x => x.Memberships).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.IsActive });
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
