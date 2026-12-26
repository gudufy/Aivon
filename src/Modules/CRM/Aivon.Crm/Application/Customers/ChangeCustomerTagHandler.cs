using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class ChangeCustomerTagHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
    TimeProvider timeProvider) : ICapabilityHandler<ChangeCustomerTagInput, bool>
{
    public async ValueTask<bool> HandleAsync(
        ChangeCustomerTagInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty || input.TagId == Guid.Empty)
            throw new ArgumentException("Customer and tag IDs cannot be empty.");
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>()
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            throw new KeyNotFoundException("Customer was not found in the current tenant.");
        if (!await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.update", cancellationToken))
            throw new UnauthorizedAccessException("The caller cannot update this customer.");
        if (customer.Status != CustomerStatus.Active)
            throw new InvalidOperationException("A disabled customer cannot change tags.");

        var tagExists = await db.Set<CustomerTag>()
            .AnyAsync(x => x.Id == input.TagId, cancellationToken);
        if (!tagExists)
            throw new KeyNotFoundException("Tag was not found in the current tenant.");

        var mapping = await db.Set<CustomerTagMapping>()
            .SingleOrDefaultAsync(x => x.CustomerId == input.CustomerId && x.TagId == input.TagId, cancellationToken);

        if (input.Attach)
        {
            if (mapping is not null)
                return false;
            db.Add(new CustomerTagMapping(
                Guid.CreateVersion7(), context.TenantId, input.CustomerId, input.TagId, timeProvider.GetUtcNow()));
            return true;
        }

        if (mapping is null)
            return false;
        db.Remove(mapping);
        return true;
    }
}
