using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Crm.Application.Customers;

internal sealed class AddCustomerFollowUpHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityHandler<AddCustomerFollowUpInput, Guid>
{
    public async ValueTask<Guid> HandleAsync(
        AddCustomerFollowUpInput input,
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
            throw new KeyNotFoundException("Customer was not found in the current tenant.");
        if (customer.Status != CustomerStatus.Active)
            throw new InvalidOperationException("A disabled customer cannot receive new follow-ups.");

        var followUp = new CustomerFollowUp(
            Guid.CreateVersion7(), context.TenantId, customer.Id, input.FollowUpType, input.Content,
            input.FollowUpAt, input.NextFollowUpAt, actorId, timeProvider.GetUtcNow());
        db.Add(followUp);
        await db.SaveChangesAsync(cancellationToken);
        return followUp.Id;
    }
}
