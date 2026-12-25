using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class SearchCustomersHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IDataScopeResolver dataScopeResolver,
    IResourceDataScopePolicy<Customer> dataScopePolicy)
    : ICapabilityHandler<SearchCustomersInput, CustomerSearchResult>
{
    public async ValueTask<CustomerSearchResult> HandleAsync(
        SearchCustomersInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var scope = await dataScopeResolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId,
            "Customer", "crm.customer.view", cancellationToken);
        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        IQueryable<Customer> query = dataScopePolicy.Apply(
            db.Set<Customer>().AsNoTracking(), scope);

        var keyword = input.Keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            query = query.Where(customer =>
                customer.Code.Contains(keyword) ||
                customer.Name.Contains(keyword) ||
                (customer.ShortName != null && customer.ShortName.Contains(keyword)));
        }

        if (input.Type is CustomerType type)
            query = query.Where(customer => customer.Type == type);
        if (input.Status is CustomerStatus status)
            query = query.Where(customer => customer.Status == status);
        if (input.OwnerUserId is Guid ownerUserId)
            query = query.Where(customer => customer.OwnerUserId == ownerUserId);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(customer => customer.Name)
            .ThenBy(customer => customer.Id)
            .Skip((input.PageNumber - 1) * input.PageSize)
            .Take(input.PageSize)
            .Select(customer => new CustomerListItem(
                customer.Id,
                customer.Code,
                customer.Name,
                customer.ShortName,
                customer.Type,
                customer.Status,
                customer.OwnerUserId,
                customer.OrganizationId,
                customer.CreatedAt))
            .ToListAsync(cancellationToken);

        return new CustomerSearchResult(items, totalCount, input.PageNumber, input.PageSize);
    }
}
