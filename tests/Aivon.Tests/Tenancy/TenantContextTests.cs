using Aivon.Runtime;
using Aivon.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantContextTests
{
    [Fact]
    public void Context_is_unresolved_until_server_sets_it()
    {
        using var provider = new ServiceCollection()
            .AddAivonTenancy()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<ITenantContext>();

        Assert.False(context.IsResolved);
        Assert.Null(context.Tenant);
        Assert.Null(context.Storage);
    }

    [Fact]
    public void Context_is_scoped_and_shared_by_accessor_and_read_only_contract()
    {
        using var provider = new ServiceCollection()
            .AddAivonTenancy()
            .BuildServiceProvider();
        using var scope = provider.CreateScope();

        var accessor = scope.ServiceProvider.GetRequiredService<ITenantContextAccessor>();
        var context = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var resolution = CreateResolution();

        accessor.Set(resolution);

        Assert.Same(context, accessor);
        Assert.True(context.IsResolved);
        Assert.Equal(resolution.Tenant, context.Tenant);
        Assert.Equal(resolution.Storage, context.Storage);
    }

    [Fact]
    public void Context_rejects_mismatched_storage_tenant()
    {
        var accessor = new Aivon.Runtime.Tenancy.ScopedTenantContextAccessor();
        var resolution = CreateResolution();
        var invalid = resolution with
        {
            Storage = resolution.Storage with { TenantId = Guid.NewGuid() }
        };

        Assert.Throws<ArgumentException>(() => accessor.Set(invalid));
        Assert.False(accessor.IsResolved);
    }

    [Fact]
    public void Context_cannot_be_overwritten_within_a_scope()
    {
        var accessor = new Aivon.Runtime.Tenancy.ScopedTenantContextAccessor();
        accessor.Set(CreateResolution());

        Assert.Throws<InvalidOperationException>(() => accessor.Set(CreateResolution()));
    }

    [Fact]
    public void Inactive_tenant_is_rejected()
    {
        var accessor = new Aivon.Runtime.Tenancy.ScopedTenantContextAccessor();
        var resolution = CreateResolution();
        var inactive = resolution with { Tenant = resolution.Tenant with { IsActive = false } };

        Assert.Throws<InvalidOperationException>(() => accessor.Set(inactive));
    }

    private static TenantResolution CreateResolution()
    {
        var tenantId = Guid.NewGuid();
        return new TenantResolution(
            new TenantDescriptor(tenantId, "tenant-a", "Tenant A", true),
            new TenantStorageBinding(tenantId, TenantDatabaseMode.Shared, "SqlServer", "shared-primary"));
    }
}
