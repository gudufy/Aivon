using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane;
using Aivon.ControlPlane.Authorization;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Organizations;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Application.Customers;
using Aivon.Crm.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class TenantOrganizationSqlServerTests
{
    [Fact]
    public async Task Organization_tree_memberships_and_scoped_role_authorization_are_tenant_safe()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonOrganization_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new PermissionDefinition("crm.customer.view", "View customer", "company.crm"));
        services.AddAivonControlPlane(connection);
        services.AddScoped<IResourceDataScopePolicy<Customer>, CustomerDataScopePolicy>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ControlDbContext>>();
        await using var db = await factory.CreateDbContextAsync();

        try
        {
            await db.Database.MigrateAsync();
            db.Tenants.Add(new TenantRecord
            {
                Id = tenantId,
                Key = $"org-{tenantId:N}",
                Name = "Organization tenant"
            });
            db.Users.Add(new UserRecord
            {
                Id = userId,
                UserName = $"org-user-{userId:N}",
                NormalizedUserName = $"ORG-USER-{userId:N}",
                DisplayName = "Organization user"
            });
            db.TenantMemberships.Add(new TenantMembershipRecord
            {
                TenantId = tenantId,
                UserId = userId,
                IsActive = true,
                Status = TenantMembershipStatus.Active
            });
            await db.SaveChangesAsync();

            var organizations = scope.ServiceProvider.GetRequiredService<ITenantOrganizationService>();
            var root = await organizations.CreateAsync(tenantId, "HQ", "Head Office");
            var child = await organizations.CreateAsync(tenantId, "SALES", "Sales", root);
            var leaf = await organizations.CreateAsync(tenantId, "EAST", "East Sales", child);
            var secondRoot = await organizations.CreateAsync(tenantId, "BRANCH", "Branch Office");

            Assert.Equal(new[] { root, child, leaf },
                await organizations.GetDescendantsAsync(tenantId, root));
            await organizations.MoveAsync(tenantId, child, secondRoot);
            Assert.Equal(new[] { secondRoot, child, leaf },
                await organizations.GetDescendantsAsync(tenantId, secondRoot));
            Assert.Equal(new[] { root },
                await organizations.GetDescendantsAsync(tenantId, root));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                organizations.MoveAsync(tenantId, secondRoot, leaf));

            await organizations.AddMemberAsync(tenantId, child, userId, "Sales lead", isPrimary: true);
            await organizations.AddMemberAsync(tenantId, secondRoot, userId, "Branch lead", isPrimary: true);
            Assert.Equal(1, await db.OrganizationMembers.CountAsync(x =>
                x.TenantId == tenantId && x.UserId == userId && x.IsPrimary && x.Status == 1));
            Assert.True(await organizations.SetPrimaryAsync(tenantId, child, userId));

            await scope.ServiceProvider.GetRequiredService<IPermissionDefinitionSynchronizer>().SyncAsync();
            var roleManagement = scope.ServiceProvider.GetRequiredService<ITenantRoleManagementService>();
            var roleId = await roleManagement.CreateRoleAsync(
                tenantId, "SalesLead", "Sales lead", ["crm.customer.view"]);
            var assignmentId = await roleManagement.AssignRoleAsync(
                tenantId, userId, roleId, "Organization", child);

            var authorizer = scope.ServiceProvider.GetRequiredService<ICapabilityAuthorizer>();
            var descriptor = new CapabilityDescriptor(
                "crm.customer.search", "Search customer", "Search customer",
                RequiredPermission: "crm.customer.view");
            var context = new CapabilityExecutionContext(
                tenantId,
                new ActorContext(userId, null, "Organization user", true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7())
            {
                OrganizationId = child
            };
            Assert.True(await authorizer.AuthorizeAsync(descriptor, context, CancellationToken.None));
            Assert.False(await authorizer.AuthorizeAsync(
                descriptor, context with { OrganizationId = secondRoot }, CancellationToken.None));

            var dataScopeManagement = scope.ServiceProvider.GetRequiredService<ITenantDataScopeManagementService>();
            await dataScopeManagement.SetAsync(
                tenantId, roleId, "Customer", "crm.customer.view", "OrganizationTree", secondRoot);
            var resourceAuthorization = scope.ServiceProvider.GetRequiredService<IResourceAuthorizationService>();
            var customerInTree = new Customer(
                Guid.CreateVersion7(), tenantId, "ORG-001", "Customer in tree",
                CustomerType.Company, userId, DateTimeOffset.UtcNow, organizationId: leaf);
            var customerOutsideTree = new Customer(
                Guid.CreateVersion7(), tenantId, "ORG-002", "Customer outside tree",
                CustomerType.Company, userId, DateTimeOffset.UtcNow, organizationId: root);
            Assert.True(await resourceAuthorization.AuthorizeAsync(
                context, customerInTree, "Customer", "crm.customer.view", CancellationToken.None));
            Assert.False(await resourceAuthorization.AuthorizeAsync(
                context, customerOutsideTree, "Customer", "crm.customer.view", CancellationToken.None));

            var fieldPermissionManagement = scope.ServiceProvider
                .GetRequiredService<ITenantFieldPermissionManagementService>();
            await fieldPermissionManagement.SetAsync(
                tenantId, roleId, "crm.customer", "ContactPhone", canRead: true, canWrite: false);
            await fieldPermissionManagement.SetAsync(
                tenantId, roleId, "crm.customer", "Email", canRead: false, canWrite: true);
            var fieldPermissionResolver = scope.ServiceProvider.GetRequiredService<IFieldPermissionResolver>();
            var fieldPolicy = new CustomerFieldPermissionPolicy(fieldPermissionResolver);
            var detail = new CustomerDetail(
                customerInTree.Id, customerInTree.Code, customerInTree.Name, null,
                CustomerType.Company, CustomerStatus.Active, "123456", "private@example.test",
                "Private address", null, leaf, DateTimeOffset.UtcNow, null, []);
            var filteredDetail = await fieldPolicy.FilterReadableFieldsAsync(
                context, detail, CancellationToken.None);
            Assert.Equal("123456", filteredDetail.ContactPhone);
            Assert.Null(filteredDetail.Email);
            Assert.Null(filteredDetail.Address);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
                await fieldPolicy.EnsureCanWriteAsync(
                    context, CancellationToken.None, ("ContactPhone", true)));
            await fieldPolicy.EnsureCanWriteAsync(
                context, CancellationToken.None, ("Email", true));

            Assert.True(await organizations.RemoveMemberAsync(tenantId, child, userId));
            Assert.False(await authorizer.AuthorizeAsync(descriptor, context, CancellationToken.None));
            Assert.NotEqual(Guid.Empty, assignmentId);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
