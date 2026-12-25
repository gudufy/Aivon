using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;

namespace Aivon.Crm.Application.Customers;

public sealed class CustomerFieldPermissionPolicy(IFieldPermissionResolver resolver)
{
    private const string EntityId = "crm.customer";

    public async ValueTask EnsureCanWriteAsync(
        CapabilityExecutionContext context,
        CancellationToken cancellationToken,
        params (string FieldName, bool HasValue)[] fields)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var permissions = await resolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId, EntityId, cancellationToken);
        foreach (var field in fields)
        {
            if (field.HasValue && !permissions.CanWrite(field.FieldName, sensitive: true))
                throw new UnauthorizedAccessException($"The caller cannot write customer field '{field.FieldName}'.");
        }
    }

    public async ValueTask<CustomerDetail> FilterReadableFieldsAsync(
        CapabilityExecutionContext context,
        CustomerDetail detail,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var permissions = await resolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId, EntityId, cancellationToken);
        return detail with
        {
            ContactPhone = permissions.CanRead("ContactPhone", sensitive: true) ? detail.ContactPhone : null,
            Email = permissions.CanRead("Email", sensitive: true) ? detail.Email : null,
            Address = permissions.CanRead("Address", sensitive: true) ? detail.Address : null
        };
    }
}
