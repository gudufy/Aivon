using Aivon.ControlPlane.Entities;
using Microsoft.EntityFrameworkCore;

namespace Aivon.ControlPlane.Persistence;

public sealed class ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options) : DbContext(options)
{
    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();
    public DbSet<UserRecord> Users => Set<UserRecord>();
    public DbSet<TenantMembershipRecord> TenantMemberships => Set<TenantMembershipRecord>();
    public DbSet<TenantStorageRecord> TenantStorage => Set<TenantStorageRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<TenantRecord>(entity =>
        {
            entity.ToTable("Tenants");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Key).HasMaxLength(80).IsRequired();
            entity.HasIndex(x => x.Key).IsUnique();
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.HasOne(x => x.Storage).WithOne(x => x.Tenant)
                .HasForeignKey<TenantStorageRecord>(x => x.TenantId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserRecord>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Subject).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => x.Subject).IsUnique();
            entity.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<TenantMembershipRecord>(entity =>
        {
            entity.ToTable("TenantMemberships");
            entity.HasKey(x => new { x.TenantId, x.UserId });
            entity.Property(x => x.Role).HasMaxLength(80).IsRequired();
            entity.HasOne(x => x.Tenant).WithMany(x => x.Memberships)
                .HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User).WithMany(x => x.Memberships)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => new { x.UserId, x.IsActive });
        });

        modelBuilder.Entity<TenantStorageRecord>(entity =>
        {
            entity.ToTable("TenantStorageBindings");
            entity.HasKey(x => x.TenantId);
            entity.Property(x => x.Provider).HasMaxLength(40).IsRequired();
            entity.Property(x => x.DatabaseKey).HasMaxLength(160).IsRequired();
            entity.Property(x => x.Mode).IsRequired();
        });
    }
}
