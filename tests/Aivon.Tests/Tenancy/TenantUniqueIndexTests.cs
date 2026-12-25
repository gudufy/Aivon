using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantUniqueIndexTests
{
    [Fact]
    public void Unique_index_must_start_with_tenant_id()
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;
        using var db = new TenantDbContext(options, Guid.NewGuid(), [new InvalidIndexContributor()]);

        var exception = Assert.Throws<InvalidOperationException>(() => _ = db.Model);
        Assert.Contains("must include TenantId as its first column", exception.Message);
    }

    private sealed class InvalidIndexContributor : ITenantModelContributor
    {
        public void Configure(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<InvalidIndexProbe>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.HasIndex(x => x.Code).IsUnique();
            });
    }

    private sealed class InvalidIndexProbe : ITenantIdentifiedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string Code { get; set; } = string.Empty;
    }
}
