using Aivon.Abstractions.Authorization;
using Aivon.Crm.Domain;

namespace Aivon.Crm.Application.Customers;

public sealed class CustomerDataScopePolicy : IResourceDataScopePolicy<Customer>
{
    public IQueryable<Customer> Apply(IQueryable<Customer> query, UserDataScope scope)
    {
        if (!scope.IsConfigured)
            return query.Where(_ => false);

        IQueryable<Customer>? result = null;
        foreach (var grant in scope.Grants)
        {
            var branch = grant.Type switch
            {
                DataScopeType.Self => query.Where(x => x.CreatedBy == scope.UserId),
                DataScopeType.Assigned => query.Where(x => x.OwnerUserId == scope.UserId),
                DataScopeType.Organization when grant.ScopeId is Guid organizationId =>
                    query.Where(x => x.OrganizationId == organizationId),
                DataScopeType.OrganizationTree when grant.OrganizationIds is { Count: > 0 } organizationIds =>
                    query.Where(x => x.OrganizationId != null && organizationIds.Contains(x.OrganizationId.Value)),
                DataScopeType.Tenant => query,
                _ => query.Where(_ => false)
            };
            result = result is null ? branch : result.Union(branch);
        }

        return result ?? query.Where(_ => false);
    }

    public bool Allows(Customer customer, UserDataScope scope)
    {
        if (customer.TenantId != scope.TenantId || !scope.IsConfigured)
            return false;

        return scope.Grants.Any(grant => grant.Type switch
        {
            DataScopeType.Self => customer.CreatedBy == scope.UserId,
            DataScopeType.Assigned => customer.OwnerUserId == scope.UserId,
            DataScopeType.Organization => grant.ScopeId is Guid organizationId &&
                                          customer.OrganizationId == organizationId,
            DataScopeType.OrganizationTree => customer.OrganizationId is Guid organizationId &&
                                              grant.OrganizationIds?.Contains(organizationId) == true,
            DataScopeType.Tenant => true,
            _ => false
        });
    }
}
