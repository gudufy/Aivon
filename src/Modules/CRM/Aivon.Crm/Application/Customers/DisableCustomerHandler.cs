using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class DisableCustomerHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityHandler<DisableCustomerInput, bool>
{
    public async ValueTask<bool> HandleAsync(
        DisableCustomerInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (input.CustomerId == Guid.Empty)
            throw new ArgumentException("Customer ID cannot be empty.", nameof(input.CustomerId));
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        await using var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var customer = await db.Set<Customer>()
            .SingleOrDefaultAsync(x => x.Id == input.CustomerId, cancellationToken);
        if (customer is null)
            return false;

        customer.Disable(actorId, timeProvider.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
