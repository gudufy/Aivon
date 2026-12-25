using Aivon.ControlPlane;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class IdentityReferenceResolverSqlServerTests
{
    [Fact]
    public async Task Identity_user_manager_creates_and_verifies_local_password_credentials()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonIdentityUser_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAivonControlPlane(connection);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<ControlDbContext>>();
        await using var db = await factory.CreateDbContextAsync();

        try
        {
            await db.Database.MigrateAsync();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<UserRecord>>();
            var user = new UserRecord
            {
                UserName = $"local-{Guid.CreateVersion7():N}",
                Email = $"local-{Guid.CreateVersion7():N}@example.test",
                DisplayName = "Local Identity User",
                IsActive = true
            };

            var createResult = await userManager.CreateAsync(user, "StrongPassword123");
            Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(x => x.Description)));
            Assert.True(await userManager.CheckPasswordAsync(user, "StrongPassword123"));
            Assert.False(await userManager.CheckPasswordAsync(user, "WrongPassword123"));
            Assert.False(string.IsNullOrWhiteSpace(user.SecurityStamp));
            Assert.Equal(user.UserName!.ToUpperInvariant(), user.NormalizedUserName);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Identity_reference_requires_an_active_user_and_active_membership_in_the_same_tenant()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = "AivonIdentityReferenceIntegration"
        }.ConnectionString;
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var activeUser = Guid.CreateVersion7();
        var inactiveUser = Guid.CreateVersion7();

        var options = new DbContextOptionsBuilder<ControlDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Control"))
            .Options;

        await using (var setup = new ControlDbContext(options))
        {
            await setup.Database.MigrateAsync();
            setup.Tenants.AddRange(
                new TenantRecord { Id = tenantA, Key = $"identity-a-{tenantA:N}", Name = "Identity A" },
                new TenantRecord { Id = tenantB, Key = $"identity-b-{tenantB:N}", Name = "Identity B" });
            setup.Users.AddRange(
                new UserRecord { Id = activeUser, UserName = $"active-{activeUser:N}", NormalizedUserName = $"ACTIVE-{activeUser:N}", DisplayName = "Active User" },
                new UserRecord { Id = inactiveUser, UserName = $"inactive-{inactiveUser:N}", NormalizedUserName = $"INACTIVE-{inactiveUser:N}", DisplayName = "Inactive User", IsActive = false });
            setup.TenantMemberships.AddRange(
                new TenantMembershipRecord { TenantId = tenantA, UserId = activeUser, IsActive = true },
                new TenantMembershipRecord { TenantId = tenantA, UserId = inactiveUser, IsActive = true });
            await setup.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAivonControlPlane(connection);
        using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IIdentityReferenceResolver>();

        Assert.True(await resolver.IsActiveTenantMemberAsync(tenantA, activeUser, CancellationToken.None));
        Assert.False(await resolver.IsActiveTenantMemberAsync(tenantA, inactiveUser, CancellationToken.None));
        Assert.False(await resolver.IsActiveTenantMemberAsync(tenantB, activeUser, CancellationToken.None));
        Assert.False(await resolver.IsActiveTenantMemberAsync(tenantA, Guid.Empty, CancellationToken.None));
    }
}
