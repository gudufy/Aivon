using System.Threading.RateLimiting;
using System.Security.Claims;
using Aivon.Api;
using Aivon.Agents.Runtime;
using Aivon.Capabilities;
using Aivon.ControlPlane;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm;
using Aivon.Forms;
using Aivon.Runtime;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddAivon(modules => modules.AddModule<CrmModule>().AddModule<FormsModule>());
builder.Services.AddAivonCapabilities();
builder.Services.AddAivonAgents();
builder.Services.AddAuthentication();
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth-login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
    options.Cookie.Name = "__Host-Aivon.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
});
var configuredKeyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
if (string.IsNullOrWhiteSpace(configuredKeyRingPath) && builder.Environment.IsProduction())
    throw new InvalidOperationException(
        "DataProtection:KeyRingPath must point to durable shared storage in production.");
var keyRingPath = configuredKeyRingPath ??
                  Path.Combine(builder.Environment.ContentRootPath, ".aivon-keyring");
Directory.CreateDirectory(keyRingPath);
builder.Services.AddDataProtection()
    .SetApplicationName("Aivon")
    .PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));

var controlDatabase = builder.Configuration.GetConnectionString("ControlDatabase");
var controlPlaneConfigured = !string.IsNullOrWhiteSpace(controlDatabase);
if (!controlPlaneConfigured)
    throw new InvalidOperationException(
        "ConnectionStrings:ControlDatabase is required to run the Aivon BFF and CRM application.");
if (controlPlaneConfigured)
{
    builder.Services.AddAivonControlPlane(controlDatabase!);
    builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
        .AddIdentityCookies();

    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.Cookie.Name = "__Host-Aivon.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
    builder.Services.Configure<SecurityStampValidatorOptions>(options =>
        options.ValidationInterval = TimeSpan.FromMinutes(5));
    builder.Services.PostConfigure<CookieAuthenticationOptions>(
        IdentityConstants.ApplicationScheme, options =>
        {
            var existingValidator = options.Events.OnValidatePrincipal;
            options.Events.OnValidatePrincipal = async context =>
            {
                if (existingValidator is not null)
                    await existingValidator(context);
                if (context.Principal?.Identity?.IsAuthenticated != true)
                    return;

                var userManager = context.HttpContext.RequestServices
                    .GetRequiredService<UserManager<UserRecord>>();
                var user = await userManager.GetUserAsync(context.Principal);
                if (user is null || !user.IsActive ||
                    !Guid.TryParse(context.Principal.FindFirst("sid")?.Value, out var sessionId))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<ControlDbContext>();
                var session = await db.SessionRecords.SingleOrDefaultAsync(
                    x => x.Id == sessionId && x.UserId == user.Id);
                var now = DateTimeOffset.UtcNow;
                var claimedTenantId = Guid.TryParse(context.Principal.FindFirst("tenant_id")?.Value, out var tenantId)
                    ? tenantId
                    : (Guid?)null;
                var claimedOrganizationId = Guid.TryParse(
                    context.Principal.FindFirst("organization_id")?.Value, out var organizationId)
                    ? organizationId
                    : (Guid?)null;
                var validSession = session is not null &&
                    session.RevokedAt is null &&
                    session.ExpiresAt > now &&
                    string.Equals(session.SecurityStamp, user.SecurityStamp ?? string.Empty, StringComparison.Ordinal) &&
                    session.TenantId == claimedTenantId;
                if (validSession && claimedOrganizationId is Guid selectedOrganizationId)
                {
                    validSession = claimedTenantId is Guid selectedTenantId &&
                        await db.OrganizationMembers.AnyAsync(x =>
                            x.TenantId == selectedTenantId &&
                            x.OrganizationId == selectedOrganizationId &&
                            x.UserId == user.Id && x.Status == 1 &&
                            x.Organization.Status == 1 &&
                            x.Membership.IsActive &&
                            x.Membership.Status == TenantMembershipStatus.Active &&
                            x.Membership.Tenant.IsActive);
                }

                if (!validSession)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    return;
                }

                if (session!.LastSeenAt < now.AddMinutes(-5))
                {
                    session.LastSeenAt = now;
                    await db.SaveChangesAsync();
                }
            };
        });

    var oidcAuthority = builder.Configuration["Authentication:Oidc:Authority"];
    var oidcClientId = builder.Configuration["Authentication:Oidc:ClientId"];
    var oidcClientSecret = builder.Configuration["Authentication:Oidc:ClientSecret"];
    if (!string.IsNullOrWhiteSpace(oidcAuthority) &&
        !string.IsNullOrWhiteSpace(oidcClientId) &&
        !string.IsNullOrWhiteSpace(oidcClientSecret))
    {
        builder.Services.AddAuthentication()
            .AddOpenIdConnect("oidc", options =>
            {
                options.SignInScheme = IdentityConstants.ExternalScheme;
                options.Authority = oidcAuthority;
                options.ClientId = oidcClientId;
                options.ClientSecret = oidcClientSecret;
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.UsePkce = true;
                options.SaveTokens = true;
                options.GetClaimsFromUserInfoEndpoint = true;
                options.RequireHttpsMetadata = true;
                options.Scope.Clear();
                options.Scope.Add("openid");
                options.Scope.Add("profile");
                options.Scope.Add("email");
                options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
                options.ClaimActions.MapJsonKey("email_verified", "email_verified");
            });
    }
}

var app = builder.Build();
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", (AivonRuntimeState state) =>
    state.IsReady
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
app.MapGet("/api", () => Results.Ok(new
{
    name = "Aivon",
    description = "AI-Native .NET Application Framework",
    version = "0.1.0"
}));

if (controlPlaneConfigured)
{
    app.MapAivonAuthEndpoints(builder.Configuration);
    app.MapAivonBffEndpoints();
}

app.MapFallbackToFile("index.html");

app.Run();

public partial class Program { }
