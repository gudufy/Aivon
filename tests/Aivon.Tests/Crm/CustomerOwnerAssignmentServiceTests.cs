using Aivon.ControlPlane.Persistence;
using Aivon.Crm;
using Aivon.Crm.Application.Customers;
using Aivon.Crm.Domain;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Crm;

public sealed class CustomerOwnerAssignmentServiceTests
{
    [Fact]
    public async Task Owner_assignment_requires_active_membership_in_the_customer_tenant()
    {
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var customer = new Customer(
            Guid.CreateVersion7(), tenantId, "C-100", "Owner Test",
            CustomerType.Company, Guid.CreateVersion7(), DateTimeOffset.UtcNow);

        var services = new ServiceCollection();
        services.AddSingleton<IIdentityReferenceResolver>(
            new StubIdentityReferenceResolver((tenant, user) => tenant == tenantId && user == ownerId));
        new CrmModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<ICustomerOwnerAssignmentService>();

        await service.AssignAsync(customer, tenantId, ownerId, Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Equal(ownerId, customer.OwnerUserId);

        var deniedServices = new ServiceCollection();
        deniedServices.AddSingleton<IIdentityReferenceResolver>(new StubIdentityReferenceResolver((_, _) => false));
        new CrmModule().ConfigureServices(deniedServices);
        using var deniedProvider = deniedServices.BuildServiceProvider();
        var denied = deniedProvider.GetRequiredService<ICustomerOwnerAssignmentService>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            denied.AssignAsync(customer, tenantId, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task Owner_assignment_rejects_a_customer_from_another_tenant()
    {
        var customerTenant = Guid.CreateVersion7();
        var otherTenant = Guid.CreateVersion7();
        var customer = new Customer(
            Guid.CreateVersion7(), customerTenant, "C-101", "Tenant Test",
            CustomerType.Company, Guid.CreateVersion7(), DateTimeOffset.UtcNow);

        var services = new ServiceCollection();
        services.AddSingleton<IIdentityReferenceResolver>(new StubIdentityReferenceResolver((_, _) => true));
        new CrmModule().ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<ICustomerOwnerAssignmentService>();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.AssignAsync(customer, otherTenant, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None));
    }

    private sealed class StubIdentityReferenceResolver(Func<Guid, Guid, bool> isMember) : IIdentityReferenceResolver
    {
        public Task<bool> IsActiveTenantMemberAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(isMember(tenantId, userId));
    }
}
