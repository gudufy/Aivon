using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class UpdateCustomerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
    CustomerFieldPermissionPolicy fieldPermissionPolicy,
    TimeProvider timeProvider) : ICapabilityHandler<UpdateCustomerInput, CustomerDetail?>
{
    public async ValueTask<CustomerDetail?> HandleAsync(
        UpdateCustomerInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty)
            throw new ArgumentException("Customer ID cannot be empty.", nameof(input.CustomerId));
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>()
            .Include(x => x.Contacts)
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            return null;
        if (!await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.update", cancellationToken))
            throw new UnauthorizedAccessException("The caller cannot update this customer.");

        await fieldPermissionPolicy.EnsureCanWriteAsync(
            context, cancellationToken,
            ("ContactPhone", input.ContactPhone is not null),
            ("Email", input.Email is not null),
            ("Address", input.Address is not null));

        customer.UpdateBasicInfo(
            input.Name, input.ShortName, input.ContactPhone, input.Email, input.Address,
            actorId, timeProvider.GetUtcNow());

        var contacts = customer.Contacts
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.Name)
            .Select(x => new CustomerContactDetail(x.Id, x.Name, x.Position, x.Phone, x.Email, x.IsPrimary, x.Status))
            .ToArray();

        var detail = new CustomerDetail(
            customer.Id, customer.Code, customer.Name, customer.ShortName, customer.Type,
            customer.Status, customer.ContactPhone, customer.Email, customer.Address,
            customer.OwnerUserId, customer.OrganizationId, customer.CreatedAt, customer.UpdatedAt, contacts);
        return await fieldPermissionPolicy.FilterReadableFieldsAsync(context, detail, cancellationToken);
    }
}
