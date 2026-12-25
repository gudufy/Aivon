using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class CreateCustomerContactHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityHandler<CreateCustomerContactInput, CustomerContactDetail>
{
    public async ValueTask<CustomerContactDetail> HandleAsync(
        CreateCustomerContactInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty)
            throw new ArgumentException("Customer ID cannot be empty.", nameof(input.CustomerId));
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        await using var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>()
            .Include(x => x.Contacts)
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            throw new KeyNotFoundException("Customer was not found in the current tenant.");
        if (customer.Status != CustomerStatus.Active)
            throw new InvalidOperationException("A disabled customer cannot receive new contacts.");

        var now = timeProvider.GetUtcNow();
        if (input.IsPrimary)
        {
            foreach (var existing in customer.Contacts.Where(x =>
                         x.Status == CustomerContactStatus.Active && x.IsPrimary))
            {
                existing.Update(existing.Position, existing.Phone, existing.Email, false, now);
            }
        }

        var contact = new CustomerContact(Guid.CreateVersion7(), context.TenantId, customer.Id, input.Name, now);
        contact.Update(input.Position, input.Phone, input.Email, input.IsPrimary, now);
        customer.Contacts.Add(contact);
        await db.SaveChangesAsync(cancellationToken);

        return new CustomerContactDetail(
            contact.Id, contact.Name, contact.Position, contact.Phone,
            contact.Email, contact.IsPrimary, contact.Status);
    }
}
