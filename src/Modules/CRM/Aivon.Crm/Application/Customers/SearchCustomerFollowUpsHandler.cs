using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class SearchCustomerFollowUpsHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
    CustomerFieldPermissionPolicy fieldPermissionPolicy)
    : ICapabilityHandler<SearchCustomerFollowUpsInput, CustomerFollowUpSearchResult>
{
    public async ValueTask<CustomerFollowUpSearchResult> HandleAsync(
        SearchCustomerFollowUpsInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty)
            throw new ArgumentException("Customer ID cannot be empty.", nameof(input.CustomerId));
        if (input.PageNumber < 1 || input.PageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(input), "Follow-up search paging values are invalid.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>().SingleOrDefaultAsync(
            item => item.Id == input.CustomerId, cancellationToken);
        if (customer is null ||
            !await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.view", cancellationToken))
            throw new UnauthorizedAccessException("The caller cannot view follow-ups for this customer.");

        IQueryable<CustomerFollowUp> query = db.Set<CustomerFollowUp>().AsNoTracking()
            .Where(item => item.CustomerId == input.CustomerId);
        if (!string.IsNullOrWhiteSpace(input.FollowUpType))
            query = query.Where(item => item.FollowUpType == input.FollowUpType);
        var keyword = input.Keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            if (!await fieldPermissionPolicy.CanReadNestedFieldAsync(context, "FollowUps.Content", cancellationToken))
                throw new UnauthorizedAccessException("The caller cannot search follow-up content.");
            query = query.Where(item => item.Content.Contains(keyword));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(item => item.FollowUpAt)
            .ThenByDescending(item => item.Id)
            .Skip((input.PageNumber - 1) * input.PageSize)
            .Take(input.PageSize)
            .Select(item => new CustomerFollowUpDetail(
                item.Id, item.FollowUpType, item.Content, item.FollowUpAt,
                item.NextFollowUpAt, item.CreatedBy, item.CreatedAt))
            .ToListAsync(cancellationToken);

        var items = new List<CustomerFollowUpDetail>(rows.Count);
        foreach (var row in rows)
            items.Add(await fieldPermissionPolicy.FilterReadableFollowUpAsync(context, row, cancellationToken));

        return new CustomerFollowUpSearchResult(items, totalCount, input.PageNumber, input.PageSize);
    }
}
