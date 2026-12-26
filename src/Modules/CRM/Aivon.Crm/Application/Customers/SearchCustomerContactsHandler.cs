using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class SearchCustomerContactsHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
    CustomerFieldPermissionPolicy fieldPermissionPolicy)
    : ICapabilityHandler<SearchCustomerContactsInput, CustomerContactSearchResult>
{
    public async ValueTask<CustomerContactSearchResult> HandleAsync(
        SearchCustomerContactsInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty)
            throw new ArgumentException("Customer ID cannot be empty.", nameof(input.CustomerId));
        if (input.PageNumber < 1 || input.PageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(input), "Contact search paging values are invalid.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>().SingleOrDefaultAsync(
            item => item.Id == input.CustomerId, cancellationToken);
        if (customer is null ||
            !await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.view", cancellationToken))
            throw new UnauthorizedAccessException("The caller cannot view contacts for this customer.");

        IQueryable<CustomerContact> query = db.Set<CustomerContact>().AsNoTracking()
            .Where(item => item.CustomerId == input.CustomerId);
        var keyword = input.Keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            if (!await fieldPermissionPolicy.CanReadNestedFieldAsync(context, "Contacts.Name", cancellationToken))
                throw new UnauthorizedAccessException("The caller cannot search contact names.");
            query = query.Where(item => item.Name.Contains(keyword));
        }
        if (input.IsPrimary is bool isPrimary)
            query = query.Where(item => item.IsPrimary == isPrimary);
        if (input.Status is CustomerContactStatus status)
            query = query.Where(item => item.Status == status);

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(item => item.IsPrimary)
            .ThenBy(item => item.Name).ThenBy(item => item.Id)
            .Skip((input.PageNumber - 1) * input.PageSize)
            .Take(input.PageSize)
            .Select(item => new CustomerContactDetail(
                item.Id, item.Name, item.Position, item.Phone, item.Email, item.IsPrimary, item.Status))
            .ToListAsync(cancellationToken);

        var items = new List<CustomerContactDetail>(rows.Count);
        foreach (var row in rows)
            items.Add(await fieldPermissionPolicy.FilterReadableContactAsync(context, row, cancellationToken));

        return new CustomerContactSearchResult(items, totalCount, input.PageNumber, input.PageSize);
    }
}
