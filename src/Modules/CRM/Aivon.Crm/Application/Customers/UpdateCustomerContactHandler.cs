using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class UpdateCustomerContactHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
    CustomerFieldPermissionPolicy fieldPermissionPolicy,
    TimeProvider timeProvider)
    : ICapabilityHandler<UpdateCustomerContactInput, CustomerContactDetail?>
{
    public async ValueTask<CustomerContactDetail?> HandleAsync(
        UpdateCustomerContactInput input,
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
            throw new KeyNotFoundException("Customer was not found in the current tenant.");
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
            return null;
        if (contact.Status != CustomerContactStatus.Active)
            throw new InvalidOperationException("An inactive contact cannot be modified.");

        await fieldPermissionPolicy.EnsureCanWriteAsync(
            context, cancellationToken,
            ("Contacts.Name", true),
            ("Contacts.Phone", !string.IsNullOrWhiteSpace(input.Phone)),
            ("Contacts.Email", !string.IsNullOrWhiteSpace(input.Email)));

        var now = timeProvider.GetUtcNow();
        if (input.IsPrimary)
        {
            var existingPrimaryContacts = await db.Set<CustomerContact>()
                .Where(x => x.CustomerId == customer.Id &&
                            x.Id != contact.Id &&
                            x.Status == CustomerContactStatus.Active &&
                            x.IsPrimary)
                .ToListAsync(cancellationToken);
            foreach (var existing in existingPrimaryContacts)
                existing.Update(existing.Position, existing.Phone, existing.Email, false, now);
        }

        contact.Update(input.Position, input.Phone, input.Email, input.IsPrimary, now, input.Name);
        var detail = new CustomerContactDetail(
            contact.Id, contact.Name, contact.Position, contact.Phone,
            contact.Email, contact.IsPrimary, contact.Status);
        return await fieldPermissionPolicy.FilterReadableContactAsync(context, detail, cancellationToken);
    }
}
