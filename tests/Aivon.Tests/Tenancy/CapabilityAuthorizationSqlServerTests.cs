using Aivon.Capabilities;
using Aivon.ControlPlane;
using Aivon.ControlPlane.Authorization;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class CapabilityAuthorizationSqlServerTests
{
    [Fact]
    public async Task Capability_authorization_requires_active_tenant_role_permission_assignment()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = "AivonRbacIntegration"
        }.ConnectionString;

        var services = new ServiceCollection();
        services.AddSingleton(new PermissionDefinition("crm.customer.view", "查看客户", "company.crm"));
        services.AddAivonControlPlane(connection);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ControlDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<IPermissionDefinitionSynchronizer>().SyncAsync();

            var tenantId = Guid.CreateVersion7();
            var userId = Guid.CreateVersion7();
            var tenant = new TenantRecord { Id = tenantId, Key = $"rbac-{tenantId:N}", Name = "RBAC tenant" };
            var user = new UserRecord { Id = userId, UserName = $"rbac-{userId:N}", NormalizedUserName = $"RBAC-{userId:N}", DisplayName = "RBAC user" };

            db.Tenants.Add(tenant);
            db.Users.Add(user);
            db.TenantMemberships.Add(new TenantMembershipRecord
            {
                TenantId = tenantId,
                UserId = userId,
                IsActive = true
            });
            await db.SaveChangesAsync();

            var roleManager = scope.ServiceProvider.GetRequiredService<ITenantRoleManagementService>();
            var roleId = await roleManager.CreateRoleAsync(
                tenantId, "SalesStaff", "Sales staff", ["crm.customer.view"]);
            var assignmentId = await roleManager.AssignRoleAsync(tenantId, userId, roleId);
            var updatedAssignmentId = await roleManager.AssignRoleAsync(
                tenantId, userId, roleId, validTo: DateTimeOffset.UtcNow.AddHours(1));
            Assert.Equal(assignmentId, updatedAssignmentId);

            var authorizer = scope.ServiceProvider.GetRequiredService<ICapabilityAuthorizer>();
            var descriptor = new CapabilityDescriptor(
                "crm.customer.search", "查询客户", "查询客户", RequiredPermission: "crm.customer.view");
            var context = new CapabilityExecutionContext(
                tenantId,
                new ActorContext(userId, null, "RBAC user", true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7());

            Assert.True(await authorizer.AuthorizeAsync(descriptor, context, CancellationToken.None));

            var otherUserContext = context with
            {
                Actor = new ActorContext(Guid.CreateVersion7(), null, "Other user", true)
            };
            Assert.False(await authorizer.AuthorizeAsync(descriptor, otherUserContext, CancellationToken.None));

            Assert.True(await roleManager.RevokeRoleAsync(tenantId, assignmentId));
            Assert.False(await authorizer.AuthorizeAsync(descriptor, context, CancellationToken.None));
        }
    }
}
