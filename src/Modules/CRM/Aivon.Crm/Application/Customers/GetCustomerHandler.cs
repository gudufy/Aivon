using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class GetCustomerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
    CustomerFieldPermissionPolicy fieldPermissionPolicy)
    : ICapabilityHandler<GetCustomerInput, CustomerDetail?>
{
    public async ValueTask<CustomerDetail?> HandleAsync(
        GetCustomerInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>()
            .AsNoTracking()
            .Include(x => x.Contacts)
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);

        if (customer is null ||
            !await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.view", cancellationToken))
            return null;

        var contacts = customer.Contacts
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.Name)
            .Select(x => new CustomerContactDetail(
                x.Id, x.Name, x.Position, x.Phone, x.Email, x.IsPrimary, x.Status))
            .ToArray();

        var detail = new CustomerDetail(
            customer.Id,
            customer.Code,
            customer.Name,
            customer.ShortName,
            customer.Type,
            customer.Status,
            customer.ContactPhone,
            customer.Email,
            customer.Address,
            customer.OwnerUserId,
            customer.OrganizationId,
            customer.CreatedAt,
            customer.UpdatedAt,
            contacts,
            Convert.ToBase64String(customer.RowVersion));
        return await fieldPermissionPolicy.FilterReadableFieldsAsync(context, detail, cancellationToken);
    }
}
