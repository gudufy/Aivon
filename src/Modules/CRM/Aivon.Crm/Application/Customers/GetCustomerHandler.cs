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
            .Include(x => x.FollowUps)
            .Include(x => x.TagMappings)
                .ThenInclude(x => x.Tag)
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

        var followUps = customer.FollowUps
            .OrderByDescending(x => x.FollowUpAt)
            .Select(x => new CustomerFollowUpDetail(
                x.Id, x.FollowUpType, x.Content, x.FollowUpAt,
                x.NextFollowUpAt, x.CreatedBy, x.CreatedAt))
            .ToArray();
        var tags = customer.TagMappings
            .Select(x => new CustomerTagDetail(x.Tag.Id, x.Tag.Code, x.Tag.Name))
            .OrderBy(x => x.Name)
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
            Convert.ToBase64String(customer.RowVersion),
            followUps,
            tags);
        return await fieldPermissionPolicy.FilterReadableFieldsAsync(context, detail, cancellationToken);
    }
}
