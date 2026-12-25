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

    [Fact]
    public void Model_cache_is_separated_by_module_contributor_set()
    {
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options;

        using var invalid = new TenantDbContext(options, Guid.NewGuid(), [new InvalidIndexContributor()]);
        using var valid = new TenantDbContext(options, Guid.NewGuid(), [new ValidIndexContributor()]);

        Assert.Throws<InvalidOperationException>(() => _ = invalid.Model);
        Assert.Contains(typeof(ValidIndexProbe), valid.Model.GetEntityTypes().Select(x => x.ClrType));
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

    private sealed class ValidIndexContributor : ITenantModelContributor
    {
        public void Configure(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<ValidIndexProbe>(entity =>
            {
                entity.HasKey(x => x.Id);
                entity.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            });
    }

    private sealed class InvalidIndexProbe : ITenantIdentifiedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string Code { get; set; } = string.Empty;
    }

    private sealed class ValidIndexProbe : ITenantIdentifiedEntity
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
        public string Code { get; set; } = string.Empty;
    }
}
