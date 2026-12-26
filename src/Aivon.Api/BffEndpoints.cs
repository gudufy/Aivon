using System.Security.Claims;
using System.Text.Json;
using Aivon.Capabilities;
using Aivon.Agents;
using Aivon.Agents.Runtime;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Organizations;
using Aivon.ControlPlane.Persistence;
using Aivon.Tenancy;
using Aivon.Metadata;
using Aivon.Forms;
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
                organizationId = principal.FindFirstValue("organization_id"),
                sessionId = principal.FindFirstValue("sid")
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
                user, false,
                [
                    new Claim("sid", session.Id.ToString()),
                    new Claim("tenant_id", request.TenantId.ToString())
                ]);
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
            if (!Guid.TryParse(httpContext.User.FindFirstValue("tenant_id"), out var tenantId))
                return Results.BadRequest(new { error = "TENANT_NOT_SELECTED" });

            var user = await userManager.GetUserAsync(httpContext.User);
            if (user is null || !user.IsActive)
                return Results.Unauthorized();

            if (request.OrganizationId is Guid requestedOrganizationId)
            {
                if (requestedOrganizationId == Guid.Empty)
                    return Results.BadRequest(new { error = "INVALID_ORGANIZATION" });
                var member = await db.OrganizationMembers.AsNoTracking().AnyAsync(x =>
                    x.TenantId == tenantId && x.OrganizationId == requestedOrganizationId &&
                    x.UserId == user.Id && x.Status == 1 && x.Organization.Status == 1 &&
                    x.Membership.IsActive && x.Membership.Status == TenantMembershipStatus.Active &&
                    x.Membership.Tenant.IsActive && x.Membership.User.IsActive,
                    cancellationToken);
                if (!member)
                    return Results.Forbid();
            }

            var sessionId = await GetActiveSessionIdAsync(db, httpContext.User, user.Id, cancellationToken);
            if (sessionId is null)
                return Results.Unauthorized();
            var session = await db.SessionRecords.SingleAsync(x => x.Id == sessionId.Value, cancellationToken);
            session.TenantId = tenantId;
            session.LastSeenAt = DateTimeOffset.UtcNow;
            db.SecurityAuditRecords.Add(CreateSecurityAudit(
                httpContext,
                request.OrganizationId is null ? "Organization.Cleared" : "Organization.Switched",
                user.Id, tenantId, "Organization", request.OrganizationId));
            await db.SaveChangesAsync(cancellationToken);

            var claims = new List<Claim>
            {
                new("sid", session.Id.ToString()),
                new("tenant_id", tenantId.ToString())
            };
            if (request.OrganizationId is Guid organizationId)
                claims.Add(new Claim("organization_id", organizationId.ToString()));
            await signInManager.SignInWithClaimsAsync(user, false, claims);
            return Results.Ok(new { tenantId, organizationId = request.OrganizationId });
        });

        group.MapPost("/session/logout", async (
            HttpContext httpContext,
            IAntiforgery antiforgery,
            SignInManager<UserRecord> signInManager) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (Guid.TryParse(httpContext.User.FindFirstValue("sid"), out var sessionId) &&
                Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                var session = await dbSessionLookup(httpContext, sessionId, userId);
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
        });

        group.MapGet("/organizations/tree", async (
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            ICapabilityAuthorizer authorizer,
            ControlDbContext db,
            CancellationToken cancellationToken) =>
        {
            var context = await CreateAuthorizedManagementContextAsync(
                httpContext, tenantResolver, authorizer, "system.organization.manage", cancellationToken);
            if (context is null)
                return Results.Forbid();

            var organizations = await db.Organizations.AsNoTracking()
                .Where(x => x.TenantId == context.TenantId)
                .OrderBy(x => x.Sort)
                .ThenBy(x => x.Name)
                .Select(x => new
                {
                    id = x.Id,
                    parentId = x.ParentId,
                    code = x.Code,
                    name = x.Name,
                    sort = x.Sort,
                    status = x.Status,
                    memberCount = db.OrganizationMembers.Count(member =>
                        member.TenantId == x.TenantId &&
                        member.OrganizationId == x.Id && member.Status == 1)
                })
                .ToListAsync(cancellationToken);
            return Results.Ok(organizations);
        });

        group.MapPost("/organizations", async (
            CreateOrganizationRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            ICapabilityAuthorizer authorizer,
            ITenantOrganizationService organizations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var context = await CreateAuthorizedManagementContextAsync(
                httpContext, tenantResolver, authorizer, "system.organization.manage", cancellationToken);
            if (context is null)
                return Results.Forbid();

            var id = await organizations.CreateAsync(
                context.TenantId, request.Code, request.Name, request.ParentId, request.Sort, cancellationToken);
            return Results.Created($"/api/bff/organizations/{id}", new { id });
        });

        group.MapPost("/organizations/{organizationId:guid}/move", async (
            Guid organizationId,
            MoveOrganizationRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            ICapabilityAuthorizer authorizer,
            ITenantOrganizationService organizations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var context = await CreateAuthorizedManagementContextAsync(
                httpContext, tenantResolver, authorizer, "system.organization.manage", cancellationToken);
            if (context is null)
                return Results.Forbid();

            await organizations.MoveAsync(
                context.TenantId, organizationId, request.NewParentId, cancellationToken);
            return Results.NoContent();
        });

        group.MapPost("/organizations/{organizationId:guid}/members", async (
            Guid organizationId,
            AddOrganizationMemberRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            ICapabilityAuthorizer authorizer,
            ITenantOrganizationService organizations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var context = await CreateAuthorizedManagementContextAsync(
                httpContext, tenantResolver, authorizer, "system.organization.manage", cancellationToken);
            if (context is null)
                return Results.Forbid();

            var id = await organizations.AddMemberAsync(
                context.TenantId, organizationId, request.UserId,
                request.Position, request.IsPrimary, cancellationToken);
            return Results.Ok(new { id });
        });

        group.MapPost("/organizations/{organizationId:guid}/members/{userId:guid}/remove", async (
            Guid organizationId,
            Guid userId,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            ICapabilityAuthorizer authorizer,
            ITenantOrganizationService organizations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var context = await CreateAuthorizedManagementContextAsync(
                httpContext, tenantResolver, authorizer, "system.organization.manage", cancellationToken);
            if (context is null)
                return Results.Forbid();

            var removed = await organizations.RemoveMemberAsync(
                context.TenantId, organizationId, userId, cancellationToken);
            return removed ? Results.NoContent() : Results.NotFound();
        });

        group.MapPost("/organizations/{organizationId:guid}/members/{userId:guid}/primary", async (
            Guid organizationId,
            Guid userId,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            ICapabilityAuthorizer authorizer,
            ITenantOrganizationService organizations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var context = await CreateAuthorizedManagementContextAsync(
                httpContext, tenantResolver, authorizer, "system.organization.manage", cancellationToken);
            if (context is null)
                return Results.Forbid();

            var updated = await organizations.SetPrimaryAsync(
                context.TenantId, organizationId, userId, cancellationToken);
            return updated ? Results.NoContent() : Results.NotFound();
        });

        group.MapGet("/tenant-members", async (
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            ControlDbContext db,
            ICapabilityAuthorizer authorizer,
            CancellationToken cancellationToken) =>
        {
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
            var descriptor = new CapabilityDescriptor(
                "crm.customer.assign-owner",
                "Assign customer owner",
                "Lists active tenant members for owner assignment.",
                RequiredPermission: "crm.customer.assign-owner")
            {
                Kind = CapabilityKind.Query,
                IsEnabled = true,
                Exposure = CapabilityExposure.UI
            };
            if (!await authorizer.AuthorizeAsync(descriptor, context, cancellationToken))
                return Results.Forbid();

            var members = await db.TenantMemberships.AsNoTracking()
                .Where(x => x.TenantId == resolution.Tenant.TenantId &&
                            x.IsActive && x.Status == TenantMembershipStatus.Active &&
                            x.Tenant.IsActive && x.User.IsActive)
                .OrderBy(x => x.User.DisplayName)
                .Select(x => new
                {
                    id = x.UserId,
                    displayName = x.User.DisplayName,
                    userName = x.User.UserName
                })
                .ToListAsync(cancellationToken);
            return Results.Ok(members);
        });

        group.MapGet("/metadata/entities", async (
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            IEntityMetadataRegistry metadataRegistry,
            MetadataFieldPermissionFilter fieldPermissionFilter,
            ICapabilityAuthorizer authorizer,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            var definitions = new List<EntityDefinition>();
            foreach (var definition in metadataRegistry.GetAll().Where(x => x.IsEnabled))
            {
                if (!await AuthorizeEntityMetadataAsync(definition, authorizer, context, cancellationToken))
                    continue;
                definitions.Add(await fieldPermissionFilter.FilterAsync(
                    resolution.Tenant.TenantId, userId, GetOrganizationId(httpContext.User),
                    definition, cancellationToken));
            }
            return Results.Ok(definitions);
        });

        group.MapGet("/metadata/entities/{entityId}/queries", async (
            string entityId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            IEntityMetadataRegistry metadataRegistry,
            IQueryDefinitionRegistry queryRegistry,
            MetadataFieldPermissionFilter fieldPermissionFilter,
            QueryDefinitionPermissionFilter queryPermissionFilter,
            ICapabilityAuthorizer authorizer,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var entity = metadataRegistry.Get(entityId);
            if (entity is null || !entity.IsEnabled)
                return Results.NotFound();
            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            if (!await AuthorizeEntityMetadataAsync(entity, authorizer, context, cancellationToken))
                return Results.Forbid();

            var permissionFilteredEntity = await fieldPermissionFilter.FilterAsync(
                resolution.Tenant.TenantId, userId, GetOrganizationId(httpContext.User),
                entity, cancellationToken);
            var visibleQueries = new List<QueryDefinition>();
            foreach (var query in queryRegistry.GetForEntity(entityId).Where(x => x.IsEnabled))
            {
                if (string.IsNullOrWhiteSpace(query.RequiredPermission))
                    continue;
                var descriptor = new CapabilityDescriptor(
                    $"{query.Id}.read",
                    $"Read {query.DisplayName}",
                    $"Read query metadata for {query.DisplayName}.",
                    RequiredPermission: query.RequiredPermission)
                {
                    Kind = CapabilityKind.Query,
                    IsEnabled = true,
                    Exposure = CapabilityExposure.UI
                };
                if (!await authorizer.AuthorizeAsync(descriptor, context, cancellationToken))
                    continue;

                var filtered = queryPermissionFilter.Filter(query, permissionFilteredEntity);
                if (filtered is not null)
                    visibleQueries.Add(filtered);
            }

            return Results.Ok(visibleQueries);
        });

        group.MapPost("/metadata/entities/{entityId}/queries/{queryId}/execute", async (
            string entityId,
            string queryId,
            QueryRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            IEntityMetadataRegistry metadataRegistry,
            IQueryDefinitionRegistry queryRegistry,
            MetadataFieldPermissionFilter fieldPermissionFilter,
            QueryDefinitionPermissionFilter queryPermissionFilter,
            QueryRequestValidator queryValidator,
            CapabilityRegistry capabilityRegistry,
            ICapabilityAuthorizer authorizer,
            ICapabilityExecutor executor,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });

            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();

            var entity = metadataRegistry.Get(entityId);
            var query = queryRegistry.Get(queryId);
            if (entity is null || !entity.IsEnabled || query is null ||
                !query.IsEnabled ||
                !string.Equals(query.EntityId, entity.Name, StringComparison.OrdinalIgnoreCase))
                return Results.NotFound();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            if (!await AuthorizeEntityMetadataAsync(entity, authorizer, context, cancellationToken))
                return Results.Forbid();

            var permissionFilteredEntity = await fieldPermissionFilter.FilterAsync(
                resolution.Tenant.TenantId, userId, GetOrganizationId(httpContext.User),
                entity, cancellationToken);
            var permissionFilteredQuery = queryPermissionFilter.Filter(query, permissionFilteredEntity);
            if (permissionFilteredQuery is null)
                return Results.Forbid();

            var queryPermission = new CapabilityDescriptor(
                $"{query.Id}.read", $"Read {query.DisplayName}",
                $"Execute the {query.DisplayName} query.",
                RequiredPermission: query.RequiredPermission)
            {
                Kind = CapabilityKind.Query,
                IsEnabled = true,
                Exposure = CapabilityExposure.UI
            };
            if (string.IsNullOrWhiteSpace(query.RequiredPermission) ||
                !await authorizer.AuthorizeAsync(queryPermission, context, cancellationToken))
                return Results.Forbid();

            var searchCapabilityId = query.SearchCapabilityId;
            if (string.IsNullOrWhiteSpace(searchCapabilityId) ||
                !capabilityRegistry.TryGet(searchCapabilityId, out var searchCapability) ||
                !searchCapability.Descriptor.IsEnabled ||
                searchCapability.Descriptor.Kind != CapabilityKind.Query ||
                (searchCapability.Descriptor.Exposure & CapabilityExposure.UI) == 0 ||
                !await authorizer.AuthorizeAsync(searchCapability.Descriptor, context, cancellationToken))
                return Results.Forbid();

            var validation = queryValidator.Validate(permissionFilteredQuery, request);
            if (!validation.IsValid)
                return Results.BadRequest(new { errors = validation.Errors });

            var validated = validation.Request!;
            var arguments = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                [permissionFilteredQuery.PageArgumentName] = validated.Page,
                [permissionFilteredQuery.PageSizeArgumentName] = validated.PageSize
            };
            var entityFields = entity.Fields.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var filter in validated.Filters)
            {
                if (!permissionFilteredQuery.SearchArgumentMappings.TryGetValue(filter.FieldName, out var argumentName) ||
                    !entityFields.TryGetValue(filter.FieldName, out var field))
                    return Results.BadRequest(new { error = "QUERY_FILTER_NOT_MAPPED", field = filter.FieldName });

                if (arguments.ContainsKey(argumentName))
                    return Results.BadRequest(new { error = "DUPLICATE_QUERY_ARGUMENT_MAPPING", field = filter.FieldName });

                if (field.Kind == MetadataFieldKind.String &&
                    filter.Operator != QueryFilterOperator.Contains &&
                    !(filter.Operator == QueryFilterOperator.Equals && field.Options is { Count: > 0 }))
                    return Results.BadRequest(new { error = "QUERY_OPERATOR_NOT_SUPPORTED_BY_SEARCH_CAPABILITY", field = filter.FieldName });

                if (field.Kind != MetadataFieldKind.String &&
                    filter.Operator != QueryFilterOperator.Equals)
                    return Results.BadRequest(new { error = "QUERY_OPERATOR_NOT_SUPPORTED_BY_SEARCH_CAPABILITY", field = filter.FieldName });

                object? value;
                if (field.Kind == MetadataFieldKind.Enum)
                {
                    if (!int.TryParse(filter.Value.GetString(), out var enumValue))
                        return Results.BadRequest(new { error = "INVALID_ENUM_FILTER", field = filter.FieldName });
                    value = enumValue;
                }
                else if (field.Kind is MetadataFieldKind.Guid or MetadataFieldKind.Reference)
                {
                    if (!Guid.TryParse(filter.Value.GetString(), out var guidValue))
                        return Results.BadRequest(new { error = "INVALID_GUID_FILTER", field = filter.FieldName });
                    value = guidValue;
                }
                else
                {
                    value = filter.Value.ValueKind switch
                    {
                        JsonValueKind.String => filter.Value.GetString(),
                        JsonValueKind.Number when filter.Value.TryGetInt64(out var integer) => integer,
                        JsonValueKind.Number when filter.Value.TryGetDecimal(out var number) => number,
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => null
                    };
                }

                if (value is null)
                    return Results.BadRequest(new { error = "INVALID_QUERY_FILTER_VALUE", field = filter.FieldName });
                arguments[argumentName] = value;
            }

            var invocation = new CapabilityInvocation(
                searchCapabilityId!,
                searchCapability.Descriptor.Version,
                JsonSerializer.SerializeToElement(arguments),
                httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault());
            var result = await executor.ExecuteAsync(invocation, new CapabilityExecutionContext(
                resolution.Tenant.TenantId,
                CreateActor(httpContext.User),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = GetOrganizationId(httpContext.User)
            }, cancellationToken);

            return result.Status switch
            {
                CapabilityResultStatus.PendingApproval => Results.Accepted(value: result),
                CapabilityResultStatus.Rejected => Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                CapabilityResultStatus.Conflict => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                CapabilityResultStatus.Failed => Results.Json(result, statusCode: StatusCodes.Status500InternalServerError),
                _ => Results.Ok(result)
            };
        });

        group.MapPost("/metadata/entities/{entityId}/relationships/{relationshipName}/{parentId:guid}/execute", async (
            string entityId,
            string relationshipName,
            Guid parentId,
            QueryRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            IEntityMetadataRegistry metadataRegistry,
            IQueryDefinitionRegistry queryRegistry,
            MetadataFieldPermissionFilter fieldPermissionFilter,
            QueryDefinitionPermissionFilter queryPermissionFilter,
            QueryRequestValidator queryValidator,
            CapabilityRegistry capabilityRegistry,
            ICapabilityAuthorizer authorizer,
            ICapabilityExecutor executor,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });

            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var parentEntity = metadataRegistry.Get(entityId);
            var relationship = parentEntity?.Relationships.FirstOrDefault(item =>
                string.Equals(item.Name, relationshipName, StringComparison.OrdinalIgnoreCase));
            if (parentEntity is null || !parentEntity.IsEnabled || relationship is null || !relationship.IsVisible ||
                relationship.QueryDefinitionId is null || relationship.ParentFilterFieldName is null ||
                parentId == Guid.Empty)
                return Results.NotFound();

            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            if (!capabilityRegistry.TryGet(relationship.ListCapabilityId, out var listCapability) ||
                !listCapability.Descriptor.IsEnabled ||
                listCapability.Descriptor.Kind != CapabilityKind.Query ||
                (listCapability.Descriptor.Exposure & CapabilityExposure.UI) == 0 ||
                !await authorizer.AuthorizeAsync(listCapability.Descriptor, context, cancellationToken))
                return Results.Forbid();
            if (!await AuthorizeEntityMetadataAsync(parentEntity, authorizer, context, cancellationToken))
                return Results.Forbid();

            // Re-run the parent's detail Capability on the server. This is the resource-level
            // authorization boundary; a client-supplied parent ID is never trusted by itself.
            var parentDetailId = parentEntity.DefaultDetailCapabilityId;
            if (string.IsNullOrWhiteSpace(parentDetailId) ||
                !capabilityRegistry.TryGet(parentDetailId, out var parentCapability) ||
                !parentCapability.Descriptor.IsEnabled ||
                parentCapability.Descriptor.Kind != CapabilityKind.Query ||
                (parentCapability.Descriptor.Exposure & CapabilityExposure.UI) == 0 ||
                !await authorizer.AuthorizeAsync(parentCapability.Descriptor, context, cancellationToken))
                return Results.Forbid();

            var parentArguments = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                [parentEntity.DetailIdArgumentName] = parentId
            };
            var parentResult = await executor.ExecuteAsync(
                new CapabilityInvocation(
                    parentDetailId,
                    parentCapability.Descriptor.Version,
                    JsonSerializer.SerializeToElement(parentArguments)),
                context,
                cancellationToken);
            if (parentResult.Status != CapabilityResultStatus.Succeeded ||
                parentResult.Data is not JsonElement parentData ||
                parentData.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
                return Results.NotFound();

            var targetEntity = metadataRegistry.Get(relationship.TargetEntityId);
            var query = queryRegistry.Get(relationship.QueryDefinitionId!);
            if (targetEntity is null || !targetEntity.IsEnabled || query is null || !query.IsEnabled ||
                !string.Equals(query.EntityId, targetEntity.Name, StringComparison.OrdinalIgnoreCase))
                return Results.NotFound();
            if (!await AuthorizeEntityMetadataAsync(targetEntity, authorizer, context, cancellationToken))
                return Results.Forbid();

            var permissionFilteredEntity = await fieldPermissionFilter.FilterAsync(
                resolution.Tenant.TenantId, userId, GetOrganizationId(httpContext.User),
                targetEntity, cancellationToken);
            var permissionFilteredQuery = queryPermissionFilter.Filter(query, permissionFilteredEntity);
            if (permissionFilteredQuery is null)
                return Results.Forbid();

            var queryPermission = new CapabilityDescriptor(
                $"{query.Id}.read", $"Read {query.DisplayName}",
                $"Execute the {query.DisplayName} relationship query.",
                RequiredPermission: query.RequiredPermission)
            {
                Kind = CapabilityKind.Query,
                IsEnabled = true,
                Exposure = CapabilityExposure.UI
            };
            if (string.IsNullOrWhiteSpace(query.RequiredPermission) ||
                !await authorizer.AuthorizeAsync(queryPermission, context, cancellationToken))
                return Results.Forbid();

            var parentFilterField = relationship.ParentFilterFieldName!;
            var parentFilterDefinition = query.Filters.FirstOrDefault(item =>
                string.Equals(item.FieldName, parentFilterField, StringComparison.OrdinalIgnoreCase));
            if (parentFilterDefinition is null ||
                !query.SearchArgumentMappings.TryGetValue(parentFilterField, out var parentArgumentName))
                return Results.BadRequest(new { error = "RELATIONSHIP_PARENT_FILTER_NOT_CONFIGURED" });

            if (request.Filters?.Any(item =>
                    string.Equals(item.FieldName, parentFilterField, StringComparison.OrdinalIgnoreCase)) == true)
                return Results.BadRequest(new { error = "RELATIONSHIP_PARENT_FILTER_IS_SERVER_MANAGED" });

            // The FK is an internal query constraint. Restore its validated metadata mapping
            // after field-permission filtering so users do not need permission to read the FK.
            IReadOnlyList<QueryFilterDefinition> relationshipFilters = permissionFilteredQuery.Filters.Any(item =>
                string.Equals(item.FieldName, parentFilterField, StringComparison.OrdinalIgnoreCase))
                ? permissionFilteredQuery.Filters
                : permissionFilteredQuery.Filters.Append(parentFilterDefinition).ToArray();
            var relationshipMappings = permissionFilteredQuery.SearchArgumentMappings.ToDictionary(
                item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
            relationshipMappings[parentFilterField] = parentArgumentName;
            permissionFilteredQuery = permissionFilteredQuery with
            {
                Filters = relationshipFilters,
                SearchArgumentMappings = relationshipMappings
            };

            var filters = (request.Filters ?? [])
                .Append(new QueryFilter(
                    parentFilterField,
                    QueryFilterOperator.Equals,
                    JsonSerializer.SerializeToElement(parentId)))
                .ToArray();
            var relationshipRequest = request with { Filters = filters };
            var validation = queryValidator.Validate(permissionFilteredQuery, relationshipRequest);
            if (!validation.IsValid)
                return Results.BadRequest(new { errors = validation.Errors });

            var searchCapabilityId = permissionFilteredQuery.SearchCapabilityId;
            if (string.IsNullOrWhiteSpace(searchCapabilityId) ||
                !capabilityRegistry.TryGet(searchCapabilityId, out var searchCapability) ||
                !searchCapability.Descriptor.IsEnabled ||
                searchCapability.Descriptor.Kind != CapabilityKind.Query ||
                (searchCapability.Descriptor.Exposure & CapabilityExposure.UI) == 0 ||
                !await authorizer.AuthorizeAsync(searchCapability.Descriptor, context, cancellationToken))
                return Results.Forbid();

            var validated = validation.Request!;
            var arguments = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                [permissionFilteredQuery.PageArgumentName] = validated.Page,
                [permissionFilteredQuery.PageSizeArgumentName] = validated.PageSize
            };
            var entityFields = targetEntity.Fields.ToDictionary(item => item.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var filter in validated.Filters)
            {
                if (!permissionFilteredQuery.SearchArgumentMappings.TryGetValue(filter.FieldName, out var argumentName) ||
                    !entityFields.TryGetValue(filter.FieldName, out var field))
                    return Results.BadRequest(new { error = "QUERY_FILTER_NOT_MAPPED", field = filter.FieldName });

                if (arguments.ContainsKey(argumentName))
                    return Results.BadRequest(new { error = "DUPLICATE_QUERY_ARGUMENT_MAPPING", field = filter.FieldName });

                if (field.Kind == MetadataFieldKind.String &&
                    filter.Operator != QueryFilterOperator.Contains &&
                    !(filter.Operator == QueryFilterOperator.Equals && field.Options is { Count: > 0 }) &&
                    filter.FieldName != parentFilterField)
                    return Results.BadRequest(new { error = "QUERY_OPERATOR_NOT_SUPPORTED_BY_SEARCH_CAPABILITY", field = filter.FieldName });
                if (field.Kind != MetadataFieldKind.String &&
                    filter.Operator != QueryFilterOperator.Equals)
                    return Results.BadRequest(new { error = "QUERY_OPERATOR_NOT_SUPPORTED_BY_SEARCH_CAPABILITY", field = filter.FieldName });

                object? value;
                if (field.Kind == MetadataFieldKind.Enum)
                {
                    if (!int.TryParse(filter.Value.GetString(), out var enumValue))
                        return Results.BadRequest(new { error = "INVALID_ENUM_FILTER", field = filter.FieldName });
                    value = enumValue;
                }
                else if (field.Kind is MetadataFieldKind.Guid or MetadataFieldKind.Reference)
                {
                    if (!Guid.TryParse(filter.Value.GetString(), out var guidValue))
                        return Results.BadRequest(new { error = "INVALID_GUID_FILTER", field = filter.FieldName });
                    value = guidValue;
                }
                else
                {
                    value = filter.Value.ValueKind switch
                    {
                        JsonValueKind.String => filter.Value.GetString(),
                        JsonValueKind.Number when filter.Value.TryGetInt64(out var integer) => integer,
                        JsonValueKind.Number when filter.Value.TryGetDecimal(out var number) => number,
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        _ => null
                    };
                }

                if (value is null)
                    return Results.BadRequest(new { error = "INVALID_QUERY_FILTER_VALUE", field = filter.FieldName });
                arguments[argumentName] = value;
            }

            var invocation = new CapabilityInvocation(
                searchCapabilityId!,
                searchCapability.Descriptor.Version,
                JsonSerializer.SerializeToElement(arguments),
                httpContext.Request.Headers["Idempotency-Key"].FirstOrDefault());
            var result = await executor.ExecuteAsync(invocation, context, cancellationToken);

            return result.Status switch
            {
                CapabilityResultStatus.PendingApproval => Results.Accepted(value: result),
                CapabilityResultStatus.Rejected => Results.Json(result, statusCode: StatusCodes.Status403Forbidden),
                CapabilityResultStatus.Conflict => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                CapabilityResultStatus.Failed => Results.Json(result, statusCode: StatusCodes.Status500InternalServerError),
                _ => Results.Ok(result)
            };
        });

        group.MapGet("/metadata/entities/{entityId}", async (
            string entityId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            IEntityMetadataRegistry metadataRegistry,
            MetadataFieldPermissionFilter fieldPermissionFilter,
            CapabilityRegistry capabilityRegistry,
            ICapabilityAuthorizer authorizer,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var definition = metadataRegistry.Get(entityId);
            if (definition is null || !definition.IsEnabled)
                return Results.NotFound();
            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            if (!await AuthorizeEntityMetadataAsync(definition, authorizer, context, cancellationToken))
                return Results.Forbid();

            var filtered = await fieldPermissionFilter.FilterAsync(
                resolution.Tenant.TenantId, userId, GetOrganizationId(httpContext.User),
                definition, cancellationToken);

            async ValueTask<string?> AuthorizedUiCapabilityAsync(string? capabilityId)
            {
                if (string.IsNullOrWhiteSpace(capabilityId) ||
                    !capabilityRegistry.TryGet(capabilityId, out var capability) ||
                    !capability.Descriptor.IsEnabled ||
                    (capability.Descriptor.Exposure & CapabilityExposure.UI) == 0 ||
                    !await authorizer.AuthorizeAsync(capability.Descriptor, context, cancellationToken))
                    return null;
                return capabilityId;
            }

            return Results.Ok(filtered with
            {
                DefaultSearchCapabilityId = await AuthorizedUiCapabilityAsync(filtered.DefaultSearchCapabilityId),
                DefaultDetailCapabilityId = await AuthorizedUiCapabilityAsync(filtered.DefaultDetailCapabilityId),
                CreateCapabilityId = await AuthorizedUiCapabilityAsync(filtered.CreateCapabilityId),
                UpdateCapabilityId = await AuthorizedUiCapabilityAsync(filtered.UpdateCapabilityId),
                OwnerAssignmentCapabilityId = await AuthorizedUiCapabilityAsync(filtered.OwnerAssignmentCapabilityId),
                DisableCapabilityId = await AuthorizedUiCapabilityAsync(filtered.DisableCapabilityId)
            });
        });

        group.MapGet("/forms/{formId}", async (
            string formId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            IFormDefinitionRegistry formRegistry,
            IEntityMetadataRegistry metadataRegistry,
            MetadataFieldPermissionFilter fieldPermissionFilter,
            FormDefinitionPermissionFilter formPermissionFilter,
            CapabilityRegistry capabilityRegistry,
            ICapabilityAuthorizer authorizer,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var form = formRegistry.Get(formId);
            if (form is null)
                return Results.NotFound();
            var entity = metadataRegistry.Get(form.EntityType);
            if (entity is null || !entity.IsEnabled)
                return Results.NotFound();

            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            if (!await AuthorizeEntityMetadataAsync(entity, authorizer, context, cancellationToken))
                return Results.Forbid();

            var filteredEntity = await fieldPermissionFilter.FilterAsync(
                resolution.Tenant.TenantId, userId, GetOrganizationId(httpContext.User),
                entity, cancellationToken);
            var filteredForm = formPermissionFilter.Filter(form, filteredEntity);

            async ValueTask<bool> CanUseRelationshipCapabilityAsync(string? capabilityId)
            {
                if (string.IsNullOrWhiteSpace(capabilityId) ||
                    !capabilityRegistry.TryGet(capabilityId, out var capability) ||
                    !capability.Descriptor.IsEnabled ||
                    (capability.Descriptor.Exposure & CapabilityExposure.UI) == 0)
                    return false;

                return await authorizer.AuthorizeAsync(
                    capability.Descriptor, context, cancellationToken);
            }

            var visibleRelationships = new List<EntityRelationshipDefinition>();
            foreach (var relationship in filteredForm.Relationships)
            {
                var targetEntity = metadataRegistry.Get(relationship.TargetEntityId);
                if (targetEntity is null || !targetEntity.IsEnabled ||
                    !await AuthorizeEntityMetadataAsync(targetEntity, authorizer, context, cancellationToken) ||
                    !await CanUseRelationshipCapabilityAsync(relationship.ListCapabilityId))
                    continue;

                visibleRelationships.Add(relationship with
                {
                    CreateCapabilityId = await CanUseRelationshipCapabilityAsync(relationship.CreateCapabilityId)
                        ? relationship.CreateCapabilityId : null,
                    UpdateCapabilityId = await CanUseRelationshipCapabilityAsync(relationship.UpdateCapabilityId)
                        ? relationship.UpdateCapabilityId : null,
                    DeleteCapabilityId = await CanUseRelationshipCapabilityAsync(relationship.DeleteCapabilityId)
                        ? relationship.DeleteCapabilityId : null,
                    AssociateCapabilityId = await CanUseRelationshipCapabilityAsync(relationship.AssociateCapabilityId)
                        ? relationship.AssociateCapabilityId : null,
                    DisassociateCapabilityId = await CanUseRelationshipCapabilityAsync(relationship.DisassociateCapabilityId)
                        ? relationship.DisassociateCapabilityId : null,
                    TargetSearchCapabilityId = await CanUseRelationshipCapabilityAsync(relationship.TargetSearchCapabilityId)
                        ? relationship.TargetSearchCapabilityId : null
                });
            }

            var submissionCapability = await CanUseRelationshipCapabilityAsync(filteredForm.SubmissionCapability)
                ? filteredForm.SubmissionCapability
                : null;
            filteredForm = filteredForm with
            {
                Relationships = visibleRelationships,
                SubmissionCapability = submissionCapability
            };

            var actions = new List<FormActionDefinition>();
            foreach (var action in form.Actions)
            {
                if (string.IsNullOrWhiteSpace(action.CapabilityId))
                {
                    actions.Add(action);
                    continue;
                }
                if (!capabilityRegistry.TryGet(action.CapabilityId, out var capability) ||
                    !capability.Descriptor.IsEnabled ||
                    (capability.Descriptor.Exposure & CapabilityExposure.UI) == 0 ||
                    !await authorizer.AuthorizeAsync(capability.Descriptor, context, cancellationToken))
                    continue;
                actions.Add(action);
            }

            return Results.Ok(filteredForm with { Actions = actions });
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
                CapabilityResultStatus.Conflict => Results.Json(result, statusCode: StatusCodes.Status409Conflict),
                CapabilityResultStatus.Failed => Results.Json(result, statusCode: StatusCodes.Status500InternalServerError),
                _ => Results.Ok(result)
            };
        });

        group.MapGet("/agents/{agentId}/conversations", async (
            string agentId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentConversationService conversations,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var items = await conversations.ListAsync(
                resolution.Tenant.TenantId, userId, agentId: agentId,
                cancellationToken: cancellationToken);
            return Results.Ok(items);
        });

        group.MapPost("/agents/{agentId}/conversations", async (
            string agentId,
            CreateAgentConversationRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentConversationService conversations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            try
            {
                var created = await conversations.CreateAsync(
                    resolution.Tenant.TenantId, userId, agentId, request.Title, cancellationToken);
                return Results.Created($"/api/bff/conversations/{created.Id}", created);
            }
            catch (InvalidOperationException)
            {
                return Results.NotFound();
            }
        });

        group.MapGet("/conversations/{conversationId:guid}", async (
            Guid conversationId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentConversationService conversations,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var conversation = await conversations.GetAsync(
                resolution.Tenant.TenantId, userId, conversationId, cancellationToken);
            return conversation is null ? Results.NotFound() : Results.Ok(conversation);
        });

        group.MapGet("/conversations/{conversationId:guid}/messages", async (
            Guid conversationId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentConversationService conversations,
            CancellationToken cancellationToken,
            long afterSequence = 0,
            int pageSize = 100) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var messages = await conversations.GetMessagesAsync(
                resolution.Tenant.TenantId, userId, conversationId,
                afterSequence, pageSize, cancellationToken);
            return messages is null ? Results.NotFound() : Results.Ok(messages);
        });

        group.MapPost("/conversations/{conversationId:guid}/archive", async (
            Guid conversationId,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentConversationService conversations,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var archived = await conversations.ArchiveAsync(
                resolution.Tenant.TenantId, userId, conversationId, cancellationToken);
            return archived ? Results.NoContent() : Results.NotFound();
        });

        group.MapPost("/conversations/{conversationId:guid}/messages", async (
            Guid conversationId,
            AgentRunMessageRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentRunQueueService agentRuns,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Length > 16000)
                return Results.BadRequest(new { error = "INVALID_AGENT_MESSAGE" });

            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var context = new CapabilityExecutionContext(
                resolution.Tenant.TenantId,
                new ActorContext(userId, null, httpContext.User.Identity?.Name, true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = GetOrganizationId(httpContext.User),
                ConversationId = conversationId
            };

            AgentRunSummary queued;
            try
            {
                queued = await agentRuns.EnqueueAsync(
                    resolution.Tenant.TenantId, userId, conversationId,
                    request.Content, context, cancellationToken);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict(new { error = "AGENT_NOT_AVAILABLE" });
            }

            httpContext.Response.StatusCode = StatusCodes.Status200OK;
            httpContext.Response.ContentType = "application/x-ndjson; charset=utf-8";
            httpContext.Response.Headers.CacheControl = "no-cache";
            httpContext.Response.Headers["X-Agent-Run-Id"] = queued.Id.ToString();

            // The HTTP request only tails persisted events. Disconnecting stops this
            // reader; the hosted worker continues the AgentRun independently.
            await foreach (var runEvent in agentRuns.StreamEventsAsync(
                               resolution.Tenant.TenantId, userId, queued.Id,
                               cancellationToken: cancellationToken))
            {
                await JsonSerializer.SerializeAsync(
                    httpContext.Response.Body, runEvent, cancellationToken: cancellationToken);
                await httpContext.Response.WriteAsync("\n", cancellationToken);
                await httpContext.Response.Body.FlushAsync(cancellationToken);
            }

            return Results.Empty;
        });

        group.MapPost("/agent-runs/{runId:guid}/input", async (
            Guid runId,
            AgentRunInputRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentRunQueueService agentRuns,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Length > 16000)
                return Results.BadRequest(new { error = "INVALID_AGENT_INPUT" });

            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var context = new CapabilityExecutionContext(
                resolution.Tenant.TenantId,
                new ActorContext(userId, null, httpContext.User.Identity?.Name, true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = GetOrganizationId(httpContext.User)
            };

            try
            {
                var resumed = await agentRuns.ResumeWithInputAsync(
                    resolution.Tenant.TenantId, userId, runId,
                    request.Content, context, cancellationToken);
                return Results.Accepted($"/api/bff/agent-runs/{runId}", resumed);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict(new { error = "AGENT_RUN_NOT_WAITING_FOR_INPUT" });
            }
        });

        group.MapPost("/agent-runs/{runId:guid}/external-events", async (
            Guid runId,
            AgentExternalEventRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentRunQueueService agentRuns,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (string.IsNullOrWhiteSpace(request.EventSource) ||
                string.IsNullOrWhiteSpace(request.DeduplicationKey) ||
                string.IsNullOrWhiteSpace(request.PayloadJson))
                return Results.BadRequest(new { error = "INVALID_EXTERNAL_EVENT" });

            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var context = new CapabilityExecutionContext(
                resolution.Tenant.TenantId,
                new ActorContext(userId, null, httpContext.User.Identity?.Name, true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = GetOrganizationId(httpContext.User)
            };

            try
            {
                var receipt = await agentRuns.ResumeWithExternalEventAsync(
                    resolution.Tenant.TenantId, userId, runId,
                    request.EventSource, request.DeduplicationKey, request.PayloadJson,
                    context, cancellationToken);
                return receipt.Duplicate
                    ? Results.Ok(receipt)
                    : Results.Accepted($"/api/bff/agent-runs/{runId}", receipt);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { error = "INVALID_EXTERNAL_EVENT" });
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict(new { error = "AGENT_RUN_NOT_WAITING_FOR_EXTERNAL_EVENT_OR_EVENT_KEY_CONFLICT" });
            }
        });

        group.MapPost("/agent-runs/{runId:guid}/cancel", async (
            Guid runId,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentRunApplicationService agentRuns,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var cancelled = await agentRuns.CancelAsync(
                resolution.Tenant.TenantId, userId, runId, cancellationToken);
            return cancelled ? Results.Accepted() : Results.NotFound();
        });

        group.MapGet("/agent-runs/{runId:guid}", async (
            Guid runId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentRunApplicationService agentRuns,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var run = await agentRuns.GetRunAsync(
                resolution.Tenant.TenantId, userId, runId, cancellationToken);
            return run is null ? Results.NotFound() : Results.Ok(run);
        });

        group.MapGet("/agent-runs/{runId:guid}/events", async (
            Guid runId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentRunApplicationService agentRuns,
            CancellationToken cancellationToken,
            long afterSequence = 0,
            int pageSize = 100) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            if (!Guid.TryParse(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Results.Unauthorized();

            var events = await agentRuns.GetEventsAsync(
                resolution.Tenant.TenantId, userId, runId,
                afterSequence, pageSize, cancellationToken);
            return events is null ? Results.NotFound() : Results.Ok(events);
        });

        group.MapGet("/approvals", async (
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentApprovalApplicationService approvals,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            try
            {
                return Results.Ok(await approvals.ListPendingAsync(
                    resolution.Tenant.TenantId, context, cancellationToken));
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
        });

        group.MapGet("/approvals/{approvalId:guid}", async (
            Guid approvalId,
            HttpContext httpContext,
            ITenantResolver tenantResolver,
            AgentApprovalApplicationService approvals,
            CancellationToken cancellationToken) =>
        {
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            try
            {
                var detail = await approvals.GetAsync(
                    resolution.Tenant.TenantId, approvalId, context, cancellationToken);
                return detail is null ? Results.NotFound() : Results.Ok(detail);
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
        });

        group.MapPost("/approvals/{approvalId:guid}/approve", async (
            Guid approvalId,
            AgentApprovalDecisionRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentApprovalApplicationService approvals,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (request.Comment?.Length > 2000)
                return Results.BadRequest(new { error = "APPROVAL_COMMENT_TOO_LONG" });
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            try
            {
                var run = await approvals.ApproveAndResumeAsync(
                    resolution.Tenant.TenantId, approvalId, context, request.Comment, cancellationToken);
                return Results.Accepted($"/api/bff/agent-runs/{run.Id}", run);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict(new { error = "APPROVAL_NOT_COMPLETED" });
            }
        });

        group.MapPost("/approvals/{approvalId:guid}/reject", async (
            Guid approvalId,
            AgentApprovalDecisionRequest request,
            HttpContext httpContext,
            IAntiforgery antiforgery,
            ITenantResolver tenantResolver,
            AgentApprovalApplicationService approvals,
            CancellationToken cancellationToken) =>
        {
            if (!await AuthEndpoints.ValidateAntiforgeryAsync(antiforgery, httpContext))
                return Results.BadRequest(new { error = "ANTIFORGERY_VALIDATION_FAILED" });
            if (request.Comment?.Length > 2000)
                return Results.BadRequest(new { error = "APPROVAL_COMMENT_TOO_LONG" });
            var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
            if (resolution is null)
                return Results.Forbid();
            var context = CreateUiContext(httpContext.User, resolution.Tenant.TenantId);
            try
            {
                var run = await approvals.RejectAndResumeAsync(
                    resolution.Tenant.TenantId, approvalId, context, request.Comment, cancellationToken);
                return Results.Accepted($"/api/bff/agent-runs/{run.Id}", run);
            }
            catch (KeyNotFoundException)
            {
                return Results.NotFound();
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict(new { error = "APPROVAL_NOT_COMPLETED" });
            }
        });

        return endpoints;
    }

    private static async Task<CapabilityExecutionContext?> CreateAuthorizedManagementContextAsync(
        HttpContext httpContext,
        ITenantResolver tenantResolver,
        ICapabilityAuthorizer authorizer,
        string permissionCode,
        CancellationToken cancellationToken)
    {
        var resolution = await tenantResolver.ResolveAsync(httpContext.User, cancellationToken);
        if (resolution is null)
            return null;
        var context = new CapabilityExecutionContext(
            resolution.Tenant.TenantId,
            CreateActor(httpContext.User),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7())
        {
            OrganizationId = GetOrganizationId(httpContext.User)
        };
        var descriptor = new CapabilityDescriptor(
            "system.organization.manage",
            "Manage organizations",
            "Manage tenant organization hierarchy and memberships.",
            RequiredPermission: permissionCode)
        {
            Kind = CapabilityKind.Command,
            IsEnabled = true,
            Exposure = CapabilityExposure.UI
        };
        return await authorizer.AuthorizeAsync(descriptor, context, cancellationToken)
            ? context
            : null;
    }

    private sealed record CreateOrganizationRequest(string Code, string Name, Guid? ParentId, int Sort = 0);
    private sealed record MoveOrganizationRequest(Guid? NewParentId);
    private sealed record AddOrganizationMemberRequest(Guid UserId, string? Position, bool IsPrimary = false);

    private static async Task<SessionRecord?> dbSessionLookup(
        HttpContext httpContext, Guid sessionId, Guid userId)
    {
        var db = httpContext.RequestServices.GetRequiredService<ControlDbContext>();
        return await db.SessionRecords.SingleOrDefaultAsync(x => x.Id == sessionId && x.UserId == userId);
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

    private static SecurityAuditRecord CreateSecurityAudit(
        HttpContext httpContext,
        string eventType,
        Guid userId,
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
            IpAddress = httpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent = httpContext.Request.Headers.UserAgent.FirstOrDefault() is { Length: > 512 } agent
                ? agent[..512]
                : httpContext.Request.Headers.UserAgent.FirstOrDefault(),
            OccurredAt = DateTimeOffset.UtcNow
        };

    private static CapabilityExecutionContext CreateUiContext(ClaimsPrincipal principal, Guid tenantId) =>
        new(tenantId, CreateActor(principal), new CallerContext(CapabilityCallerType.UI), Guid.CreateVersion7())
        {
            OrganizationId = GetOrganizationId(principal)
        };

    private static async ValueTask<bool> AuthorizeEntityMetadataAsync(
        EntityDefinition definition,
        ICapabilityAuthorizer authorizer,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(definition.RequiredPermission))
            return false;
        var descriptor = new CapabilityDescriptor(
            $"{definition.Name}.metadata.read",
            $"Read {definition.DisplayName} metadata",
            $"Read metadata for {definition.DisplayName}.",
            RequiredPermission: definition.RequiredPermission)
        {
            Kind = CapabilityKind.Query,
            IsEnabled = definition.IsEnabled,
            Exposure = CapabilityExposure.UI
        };
        return await authorizer.AuthorizeAsync(descriptor, context, cancellationToken);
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

    private sealed record CreateAgentConversationRequest(string? Title);
    private sealed record AgentRunMessageRequest(string Content);
    private sealed record AgentRunInputRequest(string Content);
    private sealed record AgentExternalEventRequest(string EventSource, string DeduplicationKey, string PayloadJson);
    private sealed record AgentApprovalDecisionRequest(string? Comment);
    private sealed record SwitchTenantRequest(Guid TenantId);
    private sealed record SwitchOrganizationRequest(Guid? OrganizationId);
    private sealed record CapabilityExecuteRequest(int ContractVersion, JsonElement Arguments);
}
