using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class CreateCustomerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityHandler<CreateCustomerInput, CustomerDetail>
{
    public async ValueTask<CustomerDetail> HandleAsync(
        CreateCustomerInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var tenantId = context.TenantId;
        if (tenantId == Guid.Empty)
            throw new UnauthorizedAccessException("A trusted tenant context is required.");
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        await using var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var id = Guid.CreateVersion7();
        var code = $"CUS-{now:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}";
        var customer = new Customer(id, tenantId, code, input.Name, input.Type, actorId, now);
        customer.UpdateBasicInfo(input.Name, input.ShortName, input.ContactPhone, input.Email, input.Address, actorId, now);
        db.Add(customer);
        await db.SaveChangesAsync(cancellationToken);

        return new CustomerDetail(
            customer.Id, customer.Code, customer.Name, customer.ShortName, customer.Type,
            customer.Status, customer.ContactPhone, customer.Email, customer.Address,
            customer.OwnerUserId, customer.CreatedAt, customer.UpdatedAt, []);
    }
}
