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
            var roleId = Guid.CreateVersion7();
            var tenant = new TenantRecord { Id = tenantId, Key = $"rbac-{tenantId:N}", Name = "RBAC tenant" };
            var user = new UserRecord { Id = userId, Subject = $"subject-{userId:N}", DisplayName = "RBAC user" };
            var role = new TenantRoleRecord
            {
                Id = roleId,
                TenantId = tenantId,
                Code = "SalesStaff",
                Name = "Sales staff",
                IsActive = true
            };
            var permission = await db.PermissionDefinitions.SingleAsync(x => x.Code == "crm.customer.view");

            db.Tenants.Add(tenant);
            db.Users.Add(user);
            db.TenantMemberships.Add(new TenantMembershipRecord
            {
                TenantId = tenantId,
                UserId = userId,
                IsActive = true
            });
            db.TenantRoles.Add(role);
            db.RolePermissions.Add(new RolePermissionRecord
            {
                TenantId = tenantId,
                RoleId = roleId,
                PermissionId = permission.Id
            });
            db.TenantMemberRoles.Add(new TenantMemberRoleRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                UserId = userId,
                RoleId = roleId,
                ScopeType = "Tenant",
                Status = 1
            });
            await db.SaveChangesAsync();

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

            var assignment = await db.TenantMemberRoles.SingleAsync();
            assignment.ValidTo = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
            Assert.False(await authorizer.AuthorizeAsync(descriptor, context, CancellationToken.None));
        }
    }
}
