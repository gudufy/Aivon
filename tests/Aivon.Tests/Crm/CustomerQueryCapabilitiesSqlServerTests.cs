using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm;
using Aivon.Crm.Application.Customers;
using Aivon.Crm.Domain;
using Aivon.Crm.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Crm;

public sealed class CustomerQueryCapabilitiesSqlServerTests
{
    [Fact]
    public async Task Customer_search_and_get_capabilities_are_tenant_scoped()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = "AivonCrmCapabilityIntegration"
        }.ConnectionString;
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var customerAId = Guid.CreateVersion7();
        var customerBId = Guid.CreateVersion7();

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        await using (var dbA = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
        {
            await dbA.Database.MigrateAsync();
            dbA.Add(new Customer(customerAId, tenantA, "CA-001", "Acme North", CustomerType.Company,
                Guid.CreateVersion7(), DateTimeOffset.UtcNow));
            await dbA.SaveChangesAsync();
        }

        await using (var dbB = new TenantDbContext(options, tenantB, [new CrmTenantModelContributor()]))
        {
            dbB.Add(new Customer(customerBId, tenantB, "CB-001", "Acme South", CustomerType.Company,
                Guid.CreateVersion7(), DateTimeOffset.UtcNow));
            await dbB.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddAivonCapabilities();
        services.AddSingleton<ICapabilityAuthorizer>(new AllowAllCapabilityAuthorizer());
        services.AddSingleton<ITenantDbContextFactory>(new TestTenantDbContextFactory(options));
        new CrmModule().ConfigureServices(services);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var executor = scope.ServiceProvider.GetRequiredService<ICapabilityExecutor>();

        var contextA = new CapabilityExecutionContext(tenantA, Guid.CreateVersion7(), "UI", Guid.CreateVersion7());
        var searchA = await executor.ExecuteAsync<SearchCustomersInput, CustomerSearchResult>(
            "crm.customer.search", new SearchCustomersInput("Acme"), contextA);
        Assert.Equal(1, searchA.TotalCount);
        Assert.Equal(customerAId, Assert.Single(searchA.Items).Id);

        var contextB = new CapabilityExecutionContext(tenantB, Guid.CreateVersion7(), "UI", Guid.CreateVersion7());
        var searchB = await executor.ExecuteAsync<SearchCustomersInput, CustomerSearchResult>(
            "crm.customer.search", new SearchCustomersInput("Acme"), contextB);
        Assert.Equal(1, searchB.TotalCount);
        Assert.Equal(customerBId, Assert.Single(searchB.Items).Id);

        var hiddenCustomer = await executor.ExecuteAsync<GetCustomerInput, CustomerDetail?>(
            "crm.customer.get", new GetCustomerInput(customerAId), contextB);
        Assert.Null(hiddenCustomer);

        var visibleCustomer = await executor.ExecuteAsync<GetCustomerInput, CustomerDetail?>(
            "crm.customer.get", new GetCustomerInput(customerAId), contextA);
        Assert.NotNull(visibleCustomer);
        Assert.Equal(customerAId, visibleCustomer.Id);
    }

    private sealed class TestTenantDbContextFactory(DbContextOptions<TenantDbContext> options) : ITenantDbContextFactory
    {
        public Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]));
        }
    }

    private sealed class AllowAllCapabilityAuthorizer : ICapabilityAuthorizer
    {
        public ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
            ValueTask.FromResult(true);
    }
}
