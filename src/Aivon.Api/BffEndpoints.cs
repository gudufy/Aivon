using System.Security.Claims;
using System.Text.Json;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Tenancy;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Api;

internal static class BffEndpoints
{
    public static IEndpointRouteBuilder MapAivonBffEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/bff").RequireAuthorization();

        group.MapGet("/session", (ClaimsPrincipal principal) =>
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            return Results.Ok(new
            {
                authenticated = true,
                userId,
                userName = principal.Identity?.Name,
                tenantId = principal.FindFirstValue("tenant_id"),
                organizationId = principal.FindFirstValue("organization_id")
            });
        });

        group.MapPost("/session/tenant", async (
            SwitchTenantRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (request.TenantId == Guid.Empty)
                return Results.BadRequest(new { error = "INVALID_TENANT" });

            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var member = await db.TenantMemberships.AsNoTracking().AnyAsync(x =>
                x.TenantId == request.TenantId && x.UserId == user.Id && x.IsActive &&
                x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive,
                cancellationToken);
            if (!member)
                return Results.Forbid();

            await signInManager.SignInWithClaimsAsync(
                user, false, [new Claim("tenant_id", request.TenantId.ToString())]);
            return Results.Ok(new { tenantId = request.TenantId });
        });

        group.MapPost("/session/organization", async (
            SwitchOrganizationRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (request.OrganizationId == Guid.Empty ||
                !Guid.TryParse(httpContext.User.FindFirstValue("tenant_id"), out var tenantId))
                return Results.BadRequest(new { error = "INVALID_ORGANIZATION" });

            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var member = await db.OrganizationMembers.AsNoTracking().AnyAsync(x =>
                x.TenantId == tenantId && x.OrganizationId == request.OrganizationId &&
                x.UserId == user.Id && x.Status == 1 && x.Organization.Status == 1 &&
                x.Membership.IsActive && x.Membership.Status == TenantMembershipStatus.Active &&
                x.Membership.Tenant.IsActive && x.Membership.User.IsActive,
                cancellationToken);
            if (!member)
                return Results.Forbid();

            await signInManager.SignInWithClaimsAsync(user, false,
            [
                new Claim("tenant_id", tenantId.ToString()),
                new Claim("organization_id", request.OrganizationId.ToString())
            ]);
            return Results.Ok(new { tenantId, organizationId = request.OrganizationId });
        });

        group.MapPost("/session/logout", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            SignInManager<UserRecord> signInManager) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            await signInManager.SignOutAsync();
            return Results.NoContent();
        });

        group.MapGet("/capabilities", async (
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            CapabilityRegistry registry,
            ICapabilityAuthorizer authorizer,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();

            var actor = CreateActor(httpContext.User);
            var context = new CapabilityExecutionContext(
                resolution.Tenant.TenantId,
                actor,
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = GetOrganizationId(httpContext.User)
            };
            var visible = new List<CapabilityDescriptor>();
            foreach (var descriptor in registry.Descriptors
                         .Where(x => x.IsEnabled && (x.Exposure & CapabilityExposure.UI) != 0))
            {
                if (await authorizer.AuthorizeAsync(descriptor, context, cancellationToken))
                    visible.Add(descriptor);
            }

            return Results.Ok(visible);
        });

        group.MapPost("/capabilities/{capabilityId}/execute", async (
            string capabilityId,
            CapabilityExecuteRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            ICapabilityExecutor executor,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (string.IsNullOrWhiteSpace(capabilityId) || request.ContractVersion < 1 ||
                request.Arguments.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                return Results.BadRequest(new { error = "INVALID_CAPABILITY_INVOCATION" });

            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();

            var context = new CapabilityExecutionContext(
                resolution.Tenant.TenantId,
                CreateActor(httpContext.User),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = GetOrganizationId(httpContext.User)
            };
            var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault();
            var result = await executor.ExecuteAsync(
                new CapabilityInvocation(
                    capabilityId,
                    request.ContractVersion,
                    request.Arguments,
                    idempotencyKey),
                context,
                cancellationToken);

            return result.Status switch
            {
                CapabilityResultStatus.PendingApproval => Results.Accepted(value: result),
                CapabilityResultStatus.Rejected => Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                CapabilityResultStatus.Failed => Results.Json(result, statusCode: StatusCodes.Status500InternalServerError),
                _ => Results.Ok(result)
            };
        });

        return endpoints;
    }

    private static ActorContext CreateActor(ClaimsPrincipal principal)
    {
        var userIdValue = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var userId = Guid.TryParse(userIdValue, out var parsed) ? parsed : (Guid?)null;
        return new ActorContext(userId, null, principal.Identity?.Name, principal.Identity?.IsAuthenticated == true);
    }

    private static Guid? GetOrganizationId(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("organization_id"), out var organizationId)
            ? organizationId
            : null;

    private sealed record SwitchTenantRequest(Guid TenantId);
    private sealed record SwitchOrganizationRequest(Guid OrganizationId);
    private sealed record CapabilityExecuteRequest(int ContractVersion, JsonElement Arguments);
}
