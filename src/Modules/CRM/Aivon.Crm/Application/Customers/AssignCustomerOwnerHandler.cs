using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class AssignCustomerOwnerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    ICustomerOwnerAssignmentService ownerAssignment,
    TimeProvider timeProvider) : ICapabilityHandler<AssignCustomerOwnerInput, bool>
{
    public async ValueTask<bool> HandleAsync(
        AssignCustomerOwnerInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty)
            throw new ArgumentException("Customer ID cannot be empty.", nameof(input.CustomerId));
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        await using var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Aivon.Crm.Domain.Customer>()
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            return false;

        await ownerAssignment.AssignAsync(
            customer, context.TenantId, input.OwnerUserId, actorId,
            timeProvider.GetUtcNow(), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
