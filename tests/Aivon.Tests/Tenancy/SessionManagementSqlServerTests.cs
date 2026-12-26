using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Tenancy;

public sealed class SessionManagementSqlServerTests
{
    [Fact]
    public async Task Sessions_are_revocable_and_security_events_are_persisted()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var userId = Guid.CreateVersion7();
        var tenantId = Guid.CreateVersion7();
        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonSessions_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<ControlDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Control"))
            .Options;

        await using var db = new ControlDbContext(options);
        try
        {
            await db.Database.MigrateAsync();
            db.Tenants.Add(new TenantRecord
            {
                Id = tenantId,
                Key = $"session-{tenantId:N}",
                Name = "Session tenant"
            });
            db.Users.Add(new UserRecord
            {
                Id = userId,
                UserName = $"session-user-{userId:N}",
                NormalizedUserName = $"SESSION-USER-{userId:N}",
                DisplayName = "Session user"
            });
            await db.SaveChangesAsync();

            var now = DateTimeOffset.UtcNow;
            var session = new SessionRecord
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                TenantId = tenantId,
                SecurityStamp = "security-stamp-v1",
                IpAddress = "127.0.0.1",
                UserAgent = "Aivon integration test",
                CreatedAt = now,
                LastSeenAt = now,
                ExpiresAt = now.AddHours(8)
            };
            db.SessionRecords.Add(session);
            db.LoginAttempts.Add(new LoginAttemptRecord
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                UserName = "session-user",
                IpAddress = "127.0.0.1",
                UserAgent = "Aivon integration test",
                Succeeded = true,
                OccurredAt = now
            });
            db.SecurityAuditRecords.Add(new SecurityAuditRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                UserId = userId,
                EventType = "Authentication.LoginSucceeded",
                IpAddress = "127.0.0.1",
                UserAgent = "Aivon integration test",
                OccurredAt = now
            });
            await db.SaveChangesAsync();

            var persisted = await db.SessionRecords.SingleAsync(x => x.Id == session.Id);
            Assert.NotEmpty(persisted.RowVersion);
            Assert.Null(persisted.RevokedAt);
            Assert.Equal(1, await db.LoginAttempts.CountAsync(x => x.UserId == userId && x.Succeeded));
            Assert.Equal(1, await db.SecurityAuditRecords.CountAsync(x => x.UserId == userId));

            persisted.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            var revoked = await db.SessionRecords.AsNoTracking().SingleAsync(x => x.Id == session.Id);
            Assert.NotNull(revoked.RevokedAt);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
