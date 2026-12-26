using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class CreateCustomerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    CustomerFieldPermissionPolicy fieldPermissionPolicy,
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

        await fieldPermissionPolicy.EnsureCanWriteAsync(
            context, cancellationToken,
            ("ContactPhone", input.ContactPhone is not null),
            ("Email", input.Email is not null),
            ("Address", input.Address is not null));

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var id = Guid.CreateVersion7();
        var code = $"CUS-{now:yyyyMMdd}-{id.ToString("N")[..8].ToUpperInvariant()}";
        var customer = new Customer(
            id, tenantId, code, input.Name, input.Type, actorId, now,
            input.ShortName, input.ContactPhone, input.Email, input.Address, context.OrganizationId);
        // New customers belong to their creator by default. This is required for
        // the Assigned data-scope policy to make the newly created record visible.
        customer.AssignOwner(actorId, actorId, now);
        db.Add(customer);
        await db.SaveChangesAsync(cancellationToken);

        var detail = new CustomerDetail(
            customer.Id, customer.Code, customer.Name, customer.ShortName, customer.Type,
            customer.Status, customer.ContactPhone, customer.Email, customer.Address,
            customer.OwnerUserId, customer.OrganizationId, customer.CreatedAt, customer.UpdatedAt, [],
            Convert.ToBase64String(customer.RowVersion));
        return await fieldPermissionPolicy.FilterReadableFieldsAsync(context, detail, cancellationToken);
    }
}
