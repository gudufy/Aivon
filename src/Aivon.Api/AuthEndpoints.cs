using System.Security.Claims;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Api;

internal static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAivonAuthEndpoints(
        this IEndpointRouteBuilder endpoints,
        IConfiguration configuration)
    {
        var group = endpoints.MapGroup("/auth");

        group.MapGet("/antiforgery", (IAntiforgery antiforgery, HttpContext httpContext) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(httpContext);
            return Results.Ok(new { requestToken = tokens.RequestToken });
        }).AllowAnonymous();

        group.MapPost("/login", async (
            LoginRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
                return Results.BadRequest(new { error = "INVALID_CREDENTIALS" });

            var user = await userManager.FindByNameAsync(request.UserName.Trim());
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var passwordResult = await signInManager.CheckPasswordSignInAsync(
                user, request.Password, lockoutOnFailure: true);
            if (!passwordResult.Succeeded)
                return Results.Unauthorized();

            var tenantIds = await db.TenantMemberships.AsNoTracking()
                .Where(x => x.UserId == user.Id && x.IsActive &&
                            x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive)
                .OrderBy(x => x.TenantId)
                .Select(x => x.TenantId)
                .ToListAsync(cancellationToken);

            var claims = tenantIds.Count == 1
                ? new[] { new Claim("tenant_id", tenantIds[0].ToString()) }
                : Array.Empty<Claim>();
            await signInManager.SignInWithClaimsAsync(user, request.RememberMe, claims);

            return Results.Ok(new
            {
                userId = user.Id,
                displayName = user.DisplayName,
                tenantSelectionRequired = tenantIds.Count != 1
            });
        }).AllowAnonymous();

        group.MapPost("/logout", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            SignInManager<UserRecord> signInManager) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            await signInManager.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();

        group.MapGet("/me", async (
            ClaimsPrincipal principal,
            UserManager<UserRecord> userManager,
            CancellationToken cancellationToken) =>
        {
            var user = await userManager.GetUserAsync(principal);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            return Results.Ok(new
            {
                userId = user.Id,
                userName = user.UserName,
                displayName = user.DisplayName,
                email = user.Email,
                tenantId = principal.FindFirstValue("tenant_id"),
                organizationId = principal.FindFirstValue("organization_id")
            });
        }).RequireAuthorization();

        group.MapGet("/tenants", async (
            ClaimsPrincipal principal,
            UserManager<UserRecord> userManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            var user = await userManager.GetUserAsync(principal);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var tenants = await db.TenantMemberships.AsNoTracking()
                .Where(x => x.UserId == user.Id && x.IsActive &&
                            x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive)
                .OrderBy(x => x.Tenant.Name)
                .Select(x => new { id = x.TenantId, key = x.Tenant.Key, name = x.Tenant.Name })
                .ToListAsync(cancellationToken);
            return Results.Ok(tenants);
        }).RequireAuthorization();

        group.MapPost("/switch-tenant", async (
            SwitchTenantRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (request.TenantId == Guid.Empty)
                return Results.BadRequest(new { error = "INVALID_TENANT" });

            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var isMember = await db.TenantMemberships.AsNoTracking().AnyAsync(x =>
                x.TenantId == request.TenantId && x.UserId == user.Id && x.IsActive &&
                x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive,
                cancellationToken);
            if (!isMember)
                return Results.Forbid();

            await signInManager.SignInWithClaimsAsync(
                user, isPersistent: false,
                [new Claim("tenant_id", request.TenantId.ToString())]);
            return Results.Ok(new { tenantId = request.TenantId });
        }).RequireAuthorization();

        group.MapGet("/organizations", async (
            ClaimsPrincipal principal,
            UserManager<UserRecord> userManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            var user = await userManager.GetUserAsync(principal);
            if (user is null || !user.IsActive ||
                !Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId))
                return Results.Unauthorized();

            var organizations = await db.OrganizationMembers.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.UserId == user.Id &&
                            x.Status == 1 && x.Organization.Status == 1 &&
                            x.Membership.IsActive &&
                            x.Membership.Status == TenantMembershipStatus.Active &&
                            x.Membership.Tenant.IsActive &&
                            x.Membership.User.IsActive)
                .OrderByDescending(x => x.IsPrimary)
                .ThenBy(x => x.Organization.Name)
                .Select(x => new
                {
                    id = x.OrganizationId,
                    name = x.Organization.Name,
                    code = x.Organization.Code,
                    position = x.Position,
                    isPrimary = x.IsPrimary
                })
                .ToListAsync(cancellationToken);
            return Results.Ok(organizations);
        }).RequireAuthorization();

        group.MapPost("/switch-organization", async (
            SwitchOrganizationRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (request.OrganizationId == Guid.Empty ||
                !Guid.TryParse(httpContext.User.FindFirstValue("tenant_id"), out var tenantId))
                return Results.BadRequest(new { error = "INVALID_ORGANIZATION" });

            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var isMember = await db.OrganizationMembers.AsNoTracking().AnyAsync(x =>
                x.TenantId == tenantId && x.OrganizationId == request.OrganizationId &&
                x.UserId == user.Id && x.Status == 1 && x.Organization.Status == 1 &&
                x.Membership.IsActive && x.Membership.Status == TenantMembershipStatus.Active &&
                x.Membership.Tenant.IsActive && x.Membership.User.IsActive,
                cancellationToken);
            if (!isMember)
                return Results.Forbid();

            await signInManager.SignInWithClaimsAsync(user, false,
            [
                new Claim("tenant_id", tenantId.ToString()),
                new Claim("organization_id", request.OrganizationId.ToString())
            ]);
            return Results.Ok(new { tenantId, organizationId = request.OrganizationId });
        }).RequireAuthorization();

        group.MapGet("/permissions", async (
            ClaimsPrincipal principal,
            UserManager<UserRecord> userManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            var user = await userManager.GetUserAsync(principal);
            if (user is null || !user.IsActive ||
                !Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId))
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var permissions = await db.TenantMemberRoles.AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.UserId == user.Id && x.Status == 1 &&
                            (x.ValidFrom == null || x.ValidFrom <= now) &&
                            (x.ValidTo == null || x.ValidTo > now) &&
                            x.Membership.IsActive &&
                            x.Membership.Status == TenantMembershipStatus.Active &&
                            x.Membership.Tenant.IsActive &&
                            x.Membership.User.IsActive &&
                            x.Membership.Tenant.IsActive &&
                            x.Role.IsActive)
                .SelectMany(x => x.Role.Permissions
                    .Where(p => p.Permission.IsEnabled)
                    .Select(p => p.Permission.Code))
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync(cancellationToken);

            return Results.Ok(permissions);
        }).RequireAuthorization();

        var oidcAuthority = configuration["Authentication:Oidc:Authority"];
        var oidcClientId = configuration["Authentication:Oidc:ClientId"];
        if (!string.IsNullOrWhiteSpace(oidcAuthority) &&
            !string.IsNullOrWhiteSpace(oidcClientId))
        {
            group.MapGet("/external/login", () =>
                Results.Challenge(
                    new AuthenticationProperties { RedirectUri = "/auth/external/callback" },
                    ["oidc"])).AllowAnonymous();

            group.MapGet("/external/callback", async (
                HttpContext httpContext,
                UserManager<UserRecord> userManager,
                SignInManager<UserRecord> signInManager,
                ControlDbContext db,
                CancellationToken cancellationToken) =>
            {
                var external = await httpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
                if (!external.Succeeded || external.Principal is null)
                    return Results.Unauthorized();

                var subject = external.Principal.FindFirstValue("sub") ??
                              external.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrWhiteSpace(subject))
                    return Results.Unauthorized();

                var provider = await db.ExternalIdentityProviders.SingleOrDefaultAsync(
                    x => x.Scheme == "oidc" && x.IsEnabled, cancellationToken);
                if (provider is null)
                {
                    provider = new ExternalIdentityProviderRecord
                    {
                        Id = Guid.CreateVersion7(),
                        Scheme = "oidc",
                        DisplayName = "OpenID Connect",
                        Authority = oidcAuthority,
                        ClientId = oidcClientId,
                        IsEnabled = true,
                        CreatedAt = DateTimeOffset.UtcNow
                    };
                    db.ExternalIdentityProviders.Add(provider);
                    await db.SaveChangesAsync(cancellationToken);
                }

                var mapping = await db.ExternalUserMappings
                    .Include(x => x.User)
                    .SingleOrDefaultAsync(x => x.ProviderId == provider.Id && x.Subject == subject,
                        cancellationToken);
                UserRecord user;
                if (mapping is not null)
                {
                    user = mapping.User;
                }
                else
                {
                    var email = external.Principal.FindFirstValue(ClaimTypes.Email) ??
                                external.Principal.FindFirstValue("email");
                    var emailVerified = bool.TryParse(
                        external.Principal.FindFirstValue("email_verified"), out var verified) && verified;
                    if (emailVerified && !string.IsNullOrWhiteSpace(email) &&
                        await userManager.FindByEmailAsync(email) is not null)
                    {
                        await httpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                        return Results.Conflict(new
                        {
                            error = "EXTERNAL_EMAIL_ALREADY_REGISTERED",
                            message = "Sign in with the existing account before linking this identity provider."
                        });
                    }

                    user = new UserRecord
                    {
                        UserName = $"oidc-{Guid.CreateVersion7():N}",
                        DisplayName = external.Principal.Identity?.Name ??
                                      email ?? "External user",
                        Email = emailVerified ? email : null,
                        EmailConfirmed = emailVerified,
                        IsActive = true,
                        CreatedAt = DateTimeOffset.UtcNow
                    };
                    var createResult = await userManager.CreateAsync(user);
                    if (!createResult.Succeeded)
                    {
                        await httpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                        return Results.Problem("The external identity could not be provisioned.");
                    }

                    db.ExternalUserMappings.Add(new ExternalUserMappingRecord
                    {
                        Id = Guid.CreateVersion7(),
                        ProviderId = provider.Id,
                        UserId = user.Id,
                        Subject = subject,
                        CreatedAt = DateTimeOffset.UtcNow
                    });
                    await db.SaveChangesAsync(cancellationToken);
                }

                await httpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                if (!user.IsActive)
                    return Results.Forbid();

                var tenantIds = await db.TenantMemberships.AsNoTracking()
                    .Where(x => x.UserId == user.Id && x.IsActive &&
                                x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive)
                    .Select(x => x.TenantId)
                    .ToListAsync(cancellationToken);
                var claims = tenantIds.Count == 1
                    ? new[] { new Claim("tenant_id", tenantIds[0].ToString()) }
                    : Array.Empty<Claim>();
                await signInManager.SignInWithClaimsAsync(user, false, claims);
                return Results.Redirect("/");
            }).AllowAnonymous();
        }

        return endpoints;
    }

    internal static async Task<bool> ValidateAntiforgeryAsync(
        IAntiforgery antiforgery,
        HttpContext httpContext)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(httpContext);
            return true;
        }
        catch (AntiforgeryValidationException)
        {
            return false;
        }
    }

    private sealed record LoginRequest(string UserName, string Password, bool RememberMe = false);
    private sealed record SwitchTenantRequest(Guid TenantId);
    private sealed record SwitchOrganizationRequest(Guid OrganizationId);
}
