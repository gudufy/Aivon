using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.ControlPlane.Authorization;

internal sealed class ResourceAuthorizationService(
    ICapabilityAuthorizer capabilityAuthorizer,
    IDataScopeResolver dataScopeResolver,
    IServiceProvider serviceProvider) : IResourceAuthorizationService
{
    public async ValueTask<bool> AuthorizeAsync<TResource>(
        CapabilityExecutionContext context,
        TResource resource,
        string resourceType,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        if (resource is not ITenantOwnedEntity tenantResource ||
            tenantResource.TenantId != context.TenantId ||
            context.TenantId == Guid.Empty ||
            context.Actor.UserId is not Guid userId ||
            userId == Guid.Empty ||
            !context.Actor.IsAuthenticated ||
            string.IsNullOrWhiteSpace(resourceType) ||
            string.IsNullOrWhiteSpace(permissionCode))
            return false;

        var permissionDescriptor = new CapabilityDescriptor(
            "resource.authorization",
            "Authorize resource access",
            "Resource-level permission gate.",
            RequiredPermission: permissionCode)
        {
            Kind = CapabilityKind.Query,
            IsEnabled = true,
            Exposure = CapabilityExposure.All
        };
        if (!await capabilityAuthorizer.AuthorizeAsync(
                permissionDescriptor, context, cancellationToken))
            return false;

        var scope = await dataScopeResolver.ResolveAsync(
            context.TenantId,
            userId,
            context.OrganizationId,
            resourceType,
            permissionCode,
            cancellationToken);
        if (!scope.IsConfigured)
            return false;

        var policy = serviceProvider.GetService<IResourceDataScopePolicy<TResource>>();
        return policy is not null && policy.Allows(resource, scope);
    }
}
