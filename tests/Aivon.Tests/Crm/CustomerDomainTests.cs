using Aivon.Crm.Domain;
using Xunit;

namespace Aivon.Tests.Crm;

public sealed class CustomerDomainTests
{
    [Fact]
    public void Customer_normalizes_basic_values_and_uses_server_tenant_context()
    {
        var tenantId = Guid.CreateVersion7();
        var customer = new Customer(
            Guid.CreateVersion7(),
            tenantId,
            " C-001 ",
            "  Example Customer  ",
            CustomerType.Company,
            Guid.CreateVersion7(),
            DateTimeOffset.UtcNow);

        Assert.Equal(tenantId, customer.TenantId);
        Assert.Equal("C-001", customer.Code);
        Assert.Equal("Example Customer", customer.Name);
        Assert.Equal(CustomerStatus.Active, customer.Status);
        Assert.True(typeof(Customer).GetProperty(nameof(Customer.TenantId))!.SetMethod!.IsPrivate);
        Assert.True(typeof(Customer).GetProperty(nameof(Customer.Code))!.SetMethod!.IsPrivate);
    }

    [Fact]
    public void Newly_created_customer_can_be_assigned_to_its_creator_as_default_owner()
    {
        var tenantId = Guid.CreateVersion7();
        var creatorId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var customer = new Customer(
            Guid.CreateVersion7(),
            tenantId,
            "C-NEW",
            "New Customer",
            CustomerType.Company,
            creatorId,
            now);

        customer.AssignOwner(creatorId, creatorId, now);

        Assert.Equal(creatorId, customer.OwnerUserId);
        Assert.Equal(creatorId, customer.CreatedBy);
    }

    [Fact]
    public void Disabled_customer_cannot_be_modified_or_reassigned()
    {
        var customer = new Customer(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            "C-002",
            "Disabled Customer",
            CustomerType.Company,
            Guid.CreateVersion7(),
            DateTimeOffset.UtcNow);
        var actorId = Guid.CreateVersion7();
        customer.Disable(actorId, DateTimeOffset.UtcNow);

        Assert.Equal(CustomerStatus.Disabled, customer.Status);
        Assert.Throws<InvalidOperationException>(() =>
            customer.UpdateBasicInfo("Changed", null, null, null, null, actorId, DateTimeOffset.UtcNow));
        Assert.Throws<InvalidOperationException>(() =>
            customer.AssignOwner(Guid.CreateVersion7(), actorId, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Invalid_customer_code_and_name_are_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new Customer(Guid.CreateVersion7(), Guid.CreateVersion7(), " ", "Name",
                CustomerType.Company, Guid.CreateVersion7(), DateTimeOffset.UtcNow));
        Assert.Throws<ArgumentException>(() =>
            new Customer(Guid.CreateVersion7(), Guid.CreateVersion7(), "C-003", " ",
                CustomerType.Company, Guid.CreateVersion7(), DateTimeOffset.UtcNow));
    }
}
