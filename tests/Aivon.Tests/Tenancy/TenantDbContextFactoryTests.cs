using Aivon.ControlPlane;
using Aivon.ControlPlane.Persistence;
using Aivon.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantDbContextFactoryTests
{
    [Fact]
    public async Task Concurrent_creation_in_one_scope_returns_one_context_and_rejects_second_tenant()
    {
        var tenantId = Guid.CreateVersion7();
        var resolver = new CountingStorageResolver(tenantId);
        var services = CreateServices(resolver);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<ITenantDbContextFactory>();

        var contexts = await Task.WhenAll(Enumerable.Range(0, 32)
            .Select(_ => factory.CreateAsync(tenantId, CancellationToken.None)));

        Assert.All(contexts, context => Assert.Same(contexts[0], context));
        Assert.Equal(1, resolver.CallCount);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            factory.CreateAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task Scoped_factory_disposes_its_context_when_scope_ends()
    {
        var tenantId = Guid.CreateVersion7();
        var services = CreateServices(new CountingStorageResolver(tenantId));
        await using var provider = services.BuildServiceProvider();
        TenantDbContext context;

        await using (var scope = provider.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<ITenantDbContextFactory>();
            context = await factory.CreateAsync(tenantId, CancellationToken.None);
            Assert.Equal(tenantId, context.CurrentTenantId);
        }

        Assert.Throws<ObjectDisposedException>(() => context.Database.CanConnect());
    }

    private static ServiceCollection CreateServices(ITenantStorageResolver resolver)
    {
        var services = new ServiceCollection();
        services.AddAivonControlPlane(
            "Server=localhost;Database=AivonFactoryLifecycleTests;User Id=sa;Password=NotUsed_123!;TrustServerCertificate=True");
        services.Replace(ServiceDescriptor.Scoped(_ => resolver));
        services.Replace(ServiceDescriptor.Singleton<ITenantConnectionStringResolver>(
            new TestConnectionStringResolver()));
        return services;
    }

    private sealed class CountingStorageResolver(Guid tenantId) : ITenantStorageResolver
    {
        private int _callCount;
        public int CallCount => Volatile.Read(ref _callCount);

        public async Task<TenantStorageBinding> ResolveAsync(
            Guid requestedTenantId, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            await Task.Delay(10, cancellationToken);
            var binding = new TenantStorageBinding(
                requestedTenantId, TenantDatabaseMode.Shared, "SqlServer", "test");
            return binding with
            {
                StorageGroupId = Guid.CreateVersion7(),
                BindingVersion = 1
            };
        }
    }

    private sealed class TestConnectionStringResolver : ITenantConnectionStringResolver
    {
        public ValueTask<string> ResolveAsync(string secretReference, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(
                "Server=localhost;Database=AivonFactoryLifecycleTests;User Id=sa;Password=NotUsed_123!;TrustServerCertificate=True");
        }
    }
}
