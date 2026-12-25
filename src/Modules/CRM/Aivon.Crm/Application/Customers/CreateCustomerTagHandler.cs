using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Domain;

namespace Aivon.Crm.Application.Customers;

internal sealed class CreateCustomerTagHandler(
    ITenantDbContextFactory tenantDbContextFactory,
    TimeProvider timeProvider) : ICapabilityHandler<CreateCustomerTagInput, CustomerTagDetail>
{
    public async ValueTask<CustomerTagDetail> HandleAsync(
        CreateCustomerTagInput input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid actorId || actorId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        await using var db = await tenantDbContextFactory.CreateAsync(context.TenantId, cancellationToken);
        var tag = new CustomerTag(Guid.CreateVersion7(), context.TenantId, input.Code, input.Name, timeProvider.GetUtcNow());
        db.Add(tag);
        await db.SaveChangesAsync(cancellationToken);
        return new CustomerTagDetail(tag.Id, tag.Code, tag.Name);
    }
}
