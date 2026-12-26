using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class AssignCustomerOwnerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    IResourceAuthorizationService resourceAuthorizationService,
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

        var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Aivon.Crm.Domain.Customer>()
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            return false;
        if (!await resourceAuthorizationService.AuthorizeAsync(
                context, customer, "Customer", "crm.customer.assign-owner", cancellationToken))
            throw new UnauthorizedAccessException("The caller cannot reassign this customer.");

        await ownerAssignment.AssignAsync(
            customer, context.TenantId, input.OwnerUserId, actorId,
            timeProvider.GetUtcNow(), cancellationToken);
        return true;
    }
}
