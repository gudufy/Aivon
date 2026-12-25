using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;

namespace Aivon.Crm.Application.Customers;

public interface ICustomerOwnerAssignmentService
{
    Task AssignAsync(
        Customer customer,
        Guid tenantId,
        Guid? ownerUserId,
        Guid actorId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken);
}

internal sealed class CustomerOwnerAssignmentService(IIdentityReferenceResolver identityReferences)
    : ICustomerOwnerAssignmentService
{
    public async Task AssignAsync(
        Customer customer,
        Guid tenantId,
        Guid? ownerUserId,
        Guid actorId,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (tenantId == Guid.Empty || customer.TenantId != tenantId)
            throw new UnauthorizedAccessException("The customer does not belong to the current tenant.");

        if (ownerUserId is Guid userId &&
            !await identityReferences.IsActiveTenantMemberAsync(tenantId, userId, cancellationToken))
            throw new InvalidOperationException("The selected customer owner is not an active member of this tenant.");

        customer.AssignOwner(ownerUserId, actorId, occurredAt);
    }
}
