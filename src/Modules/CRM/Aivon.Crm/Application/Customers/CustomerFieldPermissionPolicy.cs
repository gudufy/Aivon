using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;

namespace Aivon.Crm.Application.Customers;

public sealed class CustomerFieldPermissionPolicy(IFieldPermissionResolver resolver)
{
    private const string EntityId = "crm.customer";

    public async ValueTask<CustomerWritableFields> GetWritableFieldsAsync(
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var permissions = await resolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId, EntityId, cancellationToken);
        return new CustomerWritableFields(
            permissions.CanWrite("ContactPhone", sensitive: true),
            permissions.CanWrite("Email", sensitive: true),
            permissions.CanWrite("Address", sensitive: true));
    }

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

    public async ValueTask<CustomerFollowUpDetail> FilterReadableFollowUpAsync(
        CapabilityExecutionContext context,
        CustomerFollowUpDetail detail,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var permissions = await resolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId, EntityId, cancellationToken);
        return detail with
        {
            Content = permissions.CanRead("FollowUps.Content", sensitive: true)
                ? detail.Content
                : "[Restricted]"
        };
    }

    public async ValueTask<bool> CanReadNestedFieldAsync(
        CapabilityExecutionContext context,
        string fieldName,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var permissions = await resolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId, EntityId, cancellationToken);
        return permissions.CanRead(fieldName, sensitive: true);
    }

    public async ValueTask<CustomerContactDetail> FilterReadableContactAsync(
        CapabilityExecutionContext context,
        CustomerContactDetail detail,
        CancellationToken cancellationToken)
    {
        if (context.Actor.UserId is not Guid userId || userId == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated user actor is required.");

        var permissions = await resolver.ResolveAsync(
            context.TenantId, userId, context.OrganizationId, EntityId, cancellationToken);
        return detail with
        {
            Name = permissions.CanRead("Contacts.Name", sensitive: true) ? detail.Name : "[Restricted]",
            Phone = permissions.CanRead("Contacts.Phone", sensitive: true) ? detail.Phone : null,
            Email = permissions.CanRead("Contacts.Email", sensitive: true) ? detail.Email : null
        };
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
            Address = permissions.CanRead("Address", sensitive: true) ? detail.Address : null,
            Contacts = detail.Contacts.Select(contact => contact with
            {
                Name = permissions.CanRead("Contacts.Name", sensitive: true) ? contact.Name : "[Restricted]",
                Phone = permissions.CanRead("Contacts.Phone", sensitive: true) ? contact.Phone : null,
                Email = permissions.CanRead("Contacts.Email", sensitive: true) ? contact.Email : null
            }).ToArray(),
            FollowUps = detail.FollowUps?.Select(followUp => followUp with
            {
                Content = permissions.CanRead("FollowUps.Content", sensitive: true)
                    ? followUp.Content
                    : "[Restricted]"
            }).ToArray()
        };
    }
}

public sealed record CustomerWritableFields(bool ContactPhone, bool Email, bool Address);
