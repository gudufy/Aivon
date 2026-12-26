using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class SearchCustomerTagsHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService)
    : ICapabilityHandler<SearchCustomerTagsInput, CustomerTagSearchResult>
{
    public async ValueTask<CustomerTagSearchResult> HandleAsync(
        SearchCustomerTagsInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");
        if (input.PageNumber < 1 || input.PageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(input), "Tag search paging values are invalid.");

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        IQueryable<CustomerTag> query = db.Set<CustomerTag>().AsNoTracking();
        var keyword = input.Keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            query = query.Where(tag =>
                tag.Code.Contains(keyword) || tag.Name.Contains(keyword));
        }

        if (input.CustomerId is Guid customerId)
        {
            var customer = await db.Set<Customer>().SingleOrDefaultAsync(
                item => item.Id == customerId, cancellationToken);
            if (customer is null ||
                !await resourceAuthorizationService.AuthorizeAsync(
                    context, customer, "Customer", "crm.customer.view", cancellationToken))
                throw new UnauthorizedAccessException("The caller cannot view tags for this customer.");

            query = query.Where(tag => db.Set<CustomerTagMapping>().Any(mapping =>
                mapping.TagId == tag.Id && mapping.CustomerId == customerId));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(tag => tag.Name)
            .ThenBy(tag => tag.Id)
            .Skip((input.PageNumber - 1) * input.PageSize)
            .Take(input.PageSize)
            .Select(tag => new CustomerTagDetail(tag.Id, tag.Code, tag.Name))
            .ToListAsync(cancellationToken);

        return new CustomerTagSearchResult(items, totalCount, input.PageNumber, input.PageSize);
    }
}
