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
            if (string.IsNullOrWhiteSpace(request.UserName) || request.UserName.Length > 256 ||
                string.IsNullOrEmpty(request.Password))
                return Results.BadRequest(new { error = "INVALID_CREDENTIALS" });

            var normalizedUserName = request.UserName.Trim();
            var user = await userManager.FindByNameAsync(normalizedUserName);
            if (user is null || !user.IsActive)
            {
                await RecordLoginAttemptAsync(db, httpContext, normalizedUserName, user?.Id,
                    succeeded: false, failureCode: user is null ? "INVALID_CREDENTIALS" : "USER_DISABLED",
                    cancellationToken);
                return Results.Unauthorized();
            }

            var passwordResult = await signInManager.CheckPasswordSignInAsync(
                user, request.Password, lockoutOnFailure: true);
            if (!passwordResult.Succeeded)
            {
                await RecordLoginAttemptAsync(db, httpContext, normalizedUserName, user.Id,
                    succeeded: false,
                    failureCode: passwordResult.IsLockedOut ? "LOCKED_OUT" : "INVALID_CREDENTIALS",
                    cancellationToken);
                return Results.Unauthorized();
            }

            var tenantIds = await db.TenantMemberships.AsNoTracking()
                .Where(x => x.UserId == user.Id && x.IsActive &&
                            x.Status == TenantMembershipStatus.Active && x.Tenant.IsActive)
                .OrderBy(x => x.TenantId)
                .Select(x => x.TenantId)
                .ToListAsync(cancellationToken);

            var now = DateTimeOffset.UtcNow;
            var session = CreateSession(user, tenantIds.Count == 1 ? tenantIds[0] : null,
                httpContext, now, request.RememberMe);
            db.SessionRecords.Add(session);
            db.LoginAttempts.Add(new LoginAttemptRecord
            {
                Id = Guid.CreateVersion7(),
                UserId = user.Id,
                UserName = normalizedUserName,
                IpAddress = GetIpAddress(httpContext),
                UserAgent = GetUserAgent(httpContext),
                Succeeded = true,
                OccurredAt = now
            });
            db.SecurityAuditRecords.Add(CreateSecurityAudit(
                httpContext, "Authentication.LoginSucceeded", user.Id,
                tenantIds.Count == 1 ? tenantIds[0] : null));
            await db.SaveChangesAsync(cancellationToken);

            var claims = new List<Claim> { new("sid", session.Id.ToString()) };
            if (tenantIds.Count == 1)
                claims.Add(new Claim("tenant_id", tenantIds[0].ToString()));
            await signInManager.SignInWithClaimsAsync(user, request.RememberMe, claims);

            return Results.Ok(new
            {
                userId = user.Id,
                displayName = user.DisplayName,
                sessionId = session.Id,
                tenantSelectionRequired = tenantIds.Count != 1
            });
        }).AllowAnonymous().RequireRateLimiting("auth-login");

        group.MapPost("/logout", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            SignInManager<UserRecord> signInManager) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (Guid.TryParse(httpContext.User.FindFirstValue("sid"), out var sessionId) &&
                Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                var session = await httpContext.RequestServices.GetRequiredService<ControlDbContext>()
                    .SessionRecords.SingleOrDefaultAsync(x => x.Id == sessionId && x.UserId == userId);
                if (session is not null && session.RevokedAt is null)
                {
                    session.RevokedAt = DateTimeOffset.UtcNow;
                    var db = httpContext.RequestServices.GetRequiredService<ControlDbContext>();
                    db.SecurityAuditRecords.Add(CreateSecurityAudit(
                        httpContext, "Authentication.Logout", userId, session.TenantId, "Session", session.Id));
                    await db.SaveChangesAsync();
                }
            }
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

            var sessionId = await GetActiveSessionIdAsync(db, httpContext.User, user.Id, cancellationToken);
            if (sessionId is null)
                return Results.Unauthorized();
            var session = await db.SessionRecords.SingleAsync(x => x.Id == sessionId.Value, cancellationToken);
            session.TenantId = request.TenantId;
            session.LastSeenAt = DateTimeOffset.UtcNow;
            db.SecurityAuditRecords.Add(CreateSecurityAudit(
                httpContext, "Tenant.Switched", user.Id, request.TenantId, "Tenant", request.TenantId));
            await db.SaveChangesAsync(cancellationToken);

            await signInManager.SignInWithClaimsAsync(
                user, isPersistent: false,
                [
                    new Claim("sid", session.Id.ToString()),
                    new Claim("tenant_id", request.TenantId.ToString())
                ]);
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

            var sessionId = await GetActiveSessionIdAsync(db, httpContext.User, user.Id, cancellationToken);
            if (sessionId is null)
                return Results.Unauthorized();
            var session = await db.SessionRecords.SingleAsync(x => x.Id == sessionId.Value, cancellationToken);
            session.TenantId = tenantId;
            session.LastSeenAt = DateTimeOffset.UtcNow;
            db.SecurityAuditRecords.Add(CreateSecurityAudit(
                httpContext, "Organization.Switched", user.Id, tenantId,
                "Organization", request.OrganizationId));
            await db.SaveChangesAsync(cancellationToken);

            await signInManager.SignInWithClaimsAsync(user, false,
            [
                new Claim("sid", session.Id.ToString()),
                new Claim("tenant_id", tenantId.ToString()),
                new Claim("organization_id", request.OrganizationId.ToString())
            ]);
            return Results.Ok(new { tenantId, organizationId = request.OrganizationId });
        }).RequireAuthorization();

        group.MapGet("/sessions", async (
            ClaimsPrincipal principal,
            UserManager<UserRecord> userManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            var user = await userManager.GetUserAsync(principal);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var currentSessionId = principal.FindFirstValue("sid");
            var sessions = await db.SessionRecords.AsNoTracking()
                .Where(x => x.UserId == user.Id && x.RevokedAt == null && x.ExpiresAt > now)
                .OrderByDescending(x => x.LastSeenAt)
                .Select(x => new
                {
                    id = x.Id,
                    tenantId = x.TenantId,
                    createdAt = x.CreatedAt,
                    lastSeenAt = x.LastSeenAt,
                    expiresAt = x.ExpiresAt,
                    ipAddress = x.IpAddress,
                    userAgent = x.UserAgent,
                    isCurrent = x.Id.ToString() == currentSessionId
                })
                .ToListAsync(cancellationToken);
            return Results.Ok(sessions);
        }).RequireAuthorization();

        group.MapPost("/sessions/{sessionId:guid}/revoke", async (
            Guid sessionId,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var session = await db.SessionRecords.SingleOrDefaultAsync(
                x => x.Id == sessionId && x.UserId == user.Id,
                cancellationToken);
            if (session is null)
                return Results.NotFound();
            if (session.RevokedAt is null)
            {
                session.RevokedAt = DateTimeOffset.UtcNow;
                db.SecurityAuditRecords.Add(CreateSecurityAudit(
                    httpContext, "Session.Revoked", user.Id, session.TenantId, "Session", session.Id));
                await db.SaveChangesAsync(cancellationToken);
            }

            if (string.Equals(httpContext.User.FindFirstValue("sid"), session.Id.ToString(), StringComparison.Ordinal))
                await signInManager.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization();

        group.MapPost("/sessions/revoke-all", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            UserManager<UserRecord> userManager,
            SignInManager<UserRecord> signInManager,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!await ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            var now = DateTimeOffset.UtcNow;
            var activeSessions = await db.SessionRecords.Where(x =>
                x.UserId == user.Id && x.RevokedAt == null && x.ExpiresAt > now)
                .ToListAsync(cancellationToken);
            foreach (var session in activeSessions)
                session.RevokedAt = now;
            db.SecurityAuditRecords.Add(CreateSecurityAudit(
                httpContext, "Session.RevokeAll", user.Id, null));
            await db.SaveChangesAsync(cancellationToken);
            await userManager.UpdateSecurityStampAsync(user);
            await signInManager.SignOutAsync();
            return Results.NoContent();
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
                var now = DateTimeOffset.UtcNow;
                var session = CreateSession(user, tenantIds.Count == 1 ? tenantIds[0] : null,
                    httpContext, now, rememberMe: false);
                db.SessionRecords.Add(session);
                db.SecurityAuditRecords.Add(CreateSecurityAudit(
                    httpContext, "Authentication.ExternalLoginSucceeded", user.Id,
                    tenantIds.Count == 1 ? tenantIds[0] : null));
                await db.SaveChangesAsync(cancellationToken);

                var claims = new List<Claim> { new("sid", session.Id.ToString()) };
                if (tenantIds.Count == 1)
                    claims.Add(new Claim("tenant_id", tenantIds[0].ToString()));
                await signInManager.SignInWithClaimsAsync(user, false, claims);
                return Results.Redirect("/");
            }).AllowAnonymous();
        }

        return endpoints;
    }

    private static SessionRecord CreateSession(
        UserRecord user,
        Guid? tenantId,
        HttpContext httpContext,
        DateTimeOffset now,
        bool rememberMe) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            TenantId = tenantId,
            SecurityStamp = user.SecurityStamp ?? string.Empty,
            IpAddress = GetIpAddress(httpContext),
            UserAgent = GetUserAgent(httpContext),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.Add(rememberMe ? TimeSpan.FromDays(30) : TimeSpan.FromHours(8))
        };

    private static SecurityAuditRecord CreateSecurityAudit(
        HttpContext httpContext,
        string eventType,
        Guid? userId,
        Guid? tenantId,
        string? resourceType = null,
        Guid? resourceId = null) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            UserId = userId,
            EventType = eventType,
            ResourceType = resourceType,
            ResourceId = resourceId,
            IpAddress = GetIpAddress(httpContext),
            UserAgent = GetUserAgent(httpContext),
            OccurredAt = DateTimeOffset.UtcNow
        };

    private static string? GetIpAddress(HttpContext httpContext) =>
        httpContext.Connection.RemoteIpAddress?.ToString();

    private static string? GetUserAgent(HttpContext httpContext)
    {
        var value = httpContext.Request.Headers.UserAgent.FirstOrDefault();
        return value is { Length: > 512 } ? value[..512] : value;
    }

    private static async Task RecordLoginAttemptAsync(
        ControlDbContext db,
        HttpContext httpContext,
        string userName,
        Guid? userId,
        bool succeeded,
        string? failureCode,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        db.LoginAttempts.Add(new LoginAttemptRecord
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            UserName = userName,
            IpAddress = GetIpAddress(httpContext),
            UserAgent = GetUserAgent(httpContext),
            Succeeded = succeeded,
            FailureCode = failureCode,
            OccurredAt = now
        });
        db.SecurityAuditRecords.Add(CreateSecurityAudit(
            httpContext,
            succeeded ? "Authentication.LoginSucceeded" : "Authentication.LoginFailed",
            userId, null));
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<Guid?> GetActiveSessionIdAsync(
        ControlDbContext db,
        ClaimsPrincipal principal,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId))
            return null;
        var now = DateTimeOffset.UtcNow;
        var session = await db.SessionRecords.SingleOrDefaultAsync(x =>
            x.Id == sessionId && x.UserId == userId &&
            x.RevokedAt == null && x.ExpiresAt > now,
            cancellationToken);
        return session?.Id;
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
