using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class DisableCustomerContactHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService)
    : ICapabilityHandler<DisableCustomerContactInput, bool>
{
    public async ValueTask<bool> HandleAsync(
        DisableCustomerContactInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty || input.ContactId == Guid.Empty)
            throw new ArgumentException("Customer and contact IDs cannot be empty.");
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>()
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            return false;
        if (!await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.update", cancellationToken))
            throw new UnauthorizedAccessException("The caller cannot update this customer.");
        if (customer.Status != CustomerStatus.Active)
            throw new InvalidOperationException("A disabled customer cannot be modified.");

        var contact = await db.Set<CustomerContact>()
            .SingleOrDefaultAsync(
                x => x.Id == input.ContactId && x.CustomerId == customer.Id,
                cancellationToken);
        if (contact is null)
            return false;

        contact.Deactivate();
        return true;
    }
}
