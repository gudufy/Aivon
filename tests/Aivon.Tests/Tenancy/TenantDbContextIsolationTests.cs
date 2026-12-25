using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantDbContextIsolationTests
{
    [Fact]
    public async Task Shared_database_filters_reads_and_stamps_writes_by_tenant()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await using (var dbA = CreateContext(databaseName, tenantA))
        {
            var record = new TenantProbe { Id = Guid.NewGuid(), Name = "Tenant A" };
            dbA.Set<TenantProbe>().Add(record);
            await dbA.SaveChangesAsync();
            Assert.Equal(tenantA, record.TenantId);
        }

        await using (var dbB = CreateContext(databaseName, tenantB))
        {
            var record = new TenantProbe { Id = Guid.NewGuid(), TenantId = tenantA, Name = "Tenant B" };
            dbB.Set<TenantProbe>().Add(record);
            await dbB.SaveChangesAsync();
            Assert.Equal(tenantB, record.TenantId);
            Assert.Empty(await dbB.Set<TenantProbe>().Where(x => x.Name == "Tenant A").ToListAsync());
            Assert.Single(await dbB.Set<TenantProbe>().ToListAsync());
        }

        await using var verifyA = CreateContext(databaseName, tenantA);
        Assert.Single(await verifyA.Set<TenantProbe>().ToListAsync());
        Assert.Equal("Tenant A", (await verifyA.Set<TenantProbe>().SingleAsync()).Name);
    }

    [Fact]
    public async Task Context_rejects_attached_foreign_tenant_update()
    {
        await using var db = CreateContext(Guid.NewGuid().ToString("N"), Guid.NewGuid());
        var foreign = new TenantProbe { Id = Guid.NewGuid(), TenantId = Guid.NewGuid(), Name = "foreign" };
        db.Attach(foreign);
        db.Entry(foreign).Property(x => x.Name).IsModified = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public void Tenant_relationship_uses_composite_tenant_foreign_key()
    {
        using var db = CreateContext(Guid.NewGuid().ToString("N"), Guid.NewGuid());
        var model = db.Model;
        var parent = model.FindEntityType(typeof(TenantParent))!;
        var child = model.FindEntityType(typeof(TenantChild))!;
        Assert.NotNull(parent.FindKey([parent.FindProperty(nameof(TenantParent.TenantId))!,
            parent.FindProperty(nameof(TenantParent.Id))!]));
        var fk = Assert.Single(child.GetForeignKeys());
        Assert.Equal(new[] { "TenantId", "ParentId" }, fk.Properties.Select(x => x.Name));
        Assert.Equal(new[] { "TenantId", "Id" }, fk.PrincipalKey.Properties.Select(x => x.Name));
    }

    [Fact]
    public void Rowversion_entity_is_configured_as_concurrency_token()
    {
        using var db = CreateContext(Guid.NewGuid().ToString("N"), Guid.NewGuid());
        var entity = db.Model.FindEntityType(typeof(TenantVersionedProbe))!;
        var rowVersion = entity.FindProperty(nameof(TenantVersionedProbe.RowVersion))!;
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    [Fact]
    public void Empty_tenant_id_is_rejected()
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        Assert.Throws<ArgumentException>(() => new TenantDbContext(options, Guid.Empty, [new ProbeModelContributor()]));
    }

    private static TenantDbContext CreateContext(string databaseName, Guid tenantId)
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase(databaseName).Options;
        return new TenantDbContext(options, tenantId, [new ProbeModelContributor()]);
    }

    private sealed class ProbeModelContributor : ITenantModelContributor
    {
        public void Configure(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TenantProbe>(e => e.HasKey(x => x.Id));
            modelBuilder.Entity<TenantParent>(e => e.HasKey(x => x.Id));
            modelBuilder.Entity<TenantChild>(e =>
            {
                e.HasKey(x => x.Id);
                e.HasOne<TenantParent>().WithMany().HasForeignKey(x => x.ParentId);
            });
            modelBuilder.Entity<TenantVersionedProbe>(e => e.HasKey(x => x.Id));
        }
    }

    private sealed class TenantProbe : ITenantIdentifiedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class TenantParent : ITenantIdentifiedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
    }

    private sealed class TenantChild : ITenantIdentifiedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public Guid ParentId { get; set; }
    }

    private sealed class TenantVersionedProbe : ITenantRowVersionedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public byte[] RowVersion { get; set; } = [];
    }
}
