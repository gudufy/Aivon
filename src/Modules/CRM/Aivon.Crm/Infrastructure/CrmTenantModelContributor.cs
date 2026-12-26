using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aivon.Crm.Infrastructure;

public sealed class CrmTenantModelContributor : ITenantModelContributor
{
    public void Configure(ModelBuilder modelBuilder)
    {
        ConfigureCustomer(modelBuilder.Entity<Customer>());
        ConfigureContact(modelBuilder.Entity<CustomerContact>());
        ConfigureFollowUp(modelBuilder.Entity<CustomerFollowUp>());
        ConfigureTag(modelBuilder.Entity<CustomerTag>());
        ConfigureTagMapping(modelBuilder.Entity<CustomerTagMapping>());
    }

    private static void ConfigureCustomer(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("CRM_Customers"); builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ShortName).HasMaxLength(100);
        builder.Property(x => x.ContactPhone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.TenantId, x.OrganizationId });
        builder.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.OwnerUserId });
        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasMany(x => x.Contacts).WithOne(x => x.Customer).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.FollowUps).WithOne(x => x.Customer).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.TagMappings).WithOne(x => x.Customer).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
    private static void ConfigureContact(EntityTypeBuilder<CustomerContact> builder)
    {
        builder.ToTable("CRM_CustomerContacts"); builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.Position).HasMaxLength(100);
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.HasIndex(x => new { x.TenantId, x.CustomerId });
    }
    private static void ConfigureFollowUp(EntityTypeBuilder<CustomerFollowUp> builder)
    {
        builder.ToTable("CRM_CustomerFollowUps"); builder.HasKey(x => x.Id);
        builder.Property(x => x.FollowUpType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Content).HasMaxLength(4000).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.CustomerId, x.FollowUpAt });
    }
    private static void ConfigureTag(EntityTypeBuilder<CustomerTag> builder)
    {
        builder.ToTable("CRM_CustomerTags"); builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        builder.HasMany(x => x.CustomerMappings).WithOne(x => x.Tag).HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Restrict);
    }
    private static void ConfigureTagMapping(EntityTypeBuilder<CustomerTagMapping> builder)
    {
        builder.ToTable("CRM_CustomerTagMappings"); builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.TenantId, x.CustomerId, x.TagId }).IsUnique();
    }
}
