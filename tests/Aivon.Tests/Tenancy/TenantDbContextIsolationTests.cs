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
            dbA.Probes.Add(record);
            await dbA.SaveChangesAsync();
            Assert.Equal(tenantA, record.TenantId);
        }

        await using (var dbB = CreateContext(databaseName, tenantB))
        {
            var record = new TenantProbe { Id = Guid.NewGuid(), TenantId = tenantA, Name = "Tenant B" };
            dbB.Probes.Add(record);
            await dbB.SaveChangesAsync();
            Assert.Equal(tenantB, record.TenantId);
            Assert.Empty(await dbB.Probes.Where(x => x.Name == "Tenant A").ToListAsync());
            Assert.Single(await dbB.Probes.ToListAsync());
        }

        await using var verifyA = CreateContext(databaseName, tenantA);
        Assert.Single(await verifyA.Probes.ToListAsync());
        Assert.Equal("Tenant A", (await verifyA.Probes.SingleAsync()).Name);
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
        public void Configure(ModelBuilder modelBuilder) => modelBuilder.Entity<TenantProbe>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(100);
        });
    }

    private sealed class TenantProbe : ITenantOwnedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string Name { get; set; } = string.Empty;
    }
}
