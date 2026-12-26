using Aivon.Agents.Runtime;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Aivon.Crm.Infrastructure;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentRunLeaseManagerTests
{
    [Fact]
    public async Task Claim_assigns_worker_lease_and_advances_fencing_generation()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var run = NewRun(tenantId, AIAgentRunStatus.Queued);
        await SeedAsync(factory, tenantId, run);
        var protector = CreateProtector();
        var manager = CreateManager(factory, protector);
        var now = DateTimeOffset.UtcNow;

        var lease = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));

        Assert.NotNull(lease);
        Assert.Equal(run.Id, lease.RunId);
        Assert.Equal("worker-a", lease.WorkerId);
        Assert.Equal(1, lease.Generation);
        Assert.Equal(now.AddSeconds(30), lease.ExpiresAt);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var persisted = await db.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        Assert.Equal(AIAgentRunStatus.Running, persisted.Status);
        var persistedLock = await db.AIAgentRunLocks.SingleAsync(x => x.AgentRunId == run.Id);
        Assert.Equal("worker-a", persistedLock.LeaseOwner);
        Assert.Equal(1, persistedLock.Generation);
        var startedEvent = await db.AIAgentRunEvents.SingleAsync(x => x.AgentRunId == run.Id);
        Assert.Equal("RunStarted", startedEvent.EventType);
        Assert.Equal(1, startedEvent.Sequence);
        Assert.Contains("worker-a",
            protector.Unprotect(tenantId, "run-event", startedEvent.Id, startedEvent.PayloadJson));
    }

    [Fact]
    public async Task Claim_waits_until_the_persisted_retry_time_and_clears_the_delay()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var run = NewRun(tenantId, AIAgentRunStatus.Queued);
        run.RetryCount = 1;
        run.NextAttemptAt = now.AddSeconds(5);
        await SeedAsync(factory, tenantId, run);
        var manager = CreateManager(factory, CreateProtector());

        var early = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));
        var due = await manager.ClaimNextAsync(
            tenantId, "worker-a", now.AddSeconds(5), TimeSpan.FromSeconds(30));

        Assert.Null(early);
        Assert.NotNull(due);
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var persisted = await db.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        Assert.Equal(1, persisted.RetryCount);
        Assert.Null(persisted.NextAttemptAt);
    }

    [Fact]
    public async Task Competing_worker_cannot_claim_a_run_already_leased()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        await SeedAsync(factory, tenantId, NewRun(tenantId, AIAgentRunStatus.Queued));
        var manager = CreateManager(factory, CreateProtector());
        var now = DateTimeOffset.UtcNow;

        var first = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));
        var second = await manager.ClaimNextAsync(
            tenantId, "worker-b", now, TimeSpan.FromSeconds(30));

        Assert.NotNull(first);
        Assert.Null(second);
    }

    [Fact]
    public async Task Claim_skips_queued_run_with_another_workers_active_lease()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var blockedRun = NewRun(tenantId, AIAgentRunStatus.Queued);
        blockedRun.CreatedAt = now;
        var availableRun = NewRun(tenantId, AIAgentRunStatus.Queued);
        availableRun.CreatedAt = now.AddSeconds(1);
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIAgentRuns.AddRange(blockedRun, availableRun);
        db.AIAgentRunLocks.Add(new AIAgentRunLock
        {
            TenantId = tenantId,
            AgentRunId = blockedRun.Id,
            LeaseOwner = "other-worker",
            LeaseExpiresAt = now.AddMinutes(1),
            LastHeartbeatAt = now,
            Generation = 4
        });
        await db.SaveChangesAsync();
        var manager = CreateManager(factory, CreateProtector());

        var lease = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));

        Assert.NotNull(lease);
        Assert.Equal(availableRun.Id, lease.RunId);
    }

    [Fact]
    public async Task Release_clears_owned_lease_and_invalidates_its_fencing_token()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var run = NewRun(tenantId, AIAgentRunStatus.Queued);
        await SeedAsync(factory, tenantId, run);
        var manager = CreateManager(factory, CreateProtector());
        var now = DateTimeOffset.UtcNow;
        var lease = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));

        var released = await manager.ReleaseAsync(lease!, now.AddSeconds(5));
        var renewed = await manager.RenewAsync(
            lease!, now.AddSeconds(6), TimeSpan.FromSeconds(30));
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var runLock = await db.AIAgentRunLocks.SingleAsync(x => x.AgentRunId == run.Id);

        Assert.True(released);
        Assert.Null(renewed);
        Assert.Null(runLock.LeaseOwner);
        Assert.Null(runLock.LeaseExpiresAt);
        Assert.Equal(lease!.Generation + 1, runLock.Generation);
    }

    [Fact]
    public async Task Heartbeat_extends_lease_without_changing_fencing_token()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        await SeedAsync(factory, tenantId, NewRun(tenantId, AIAgentRunStatus.Queued));
        var manager = CreateManager(factory, CreateProtector());
        var now = DateTimeOffset.UtcNow;
        var lease = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));

        var renewed = await manager.RenewAsync(
            lease!, now.AddSeconds(10), TimeSpan.FromSeconds(30));
        var staleRenewal = await manager.RenewAsync(
            lease!, now.AddSeconds(11), TimeSpan.FromSeconds(30));

        Assert.NotNull(renewed);
        Assert.Equal(lease!.Generation, renewed.Generation);
        Assert.Equal(now.AddSeconds(40), renewed.ExpiresAt);
        Assert.NotNull(staleRenewal);
    }

    [Fact]
    public async Task Heartbeat_stops_after_a_persisted_cancel_request()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var run = NewRun(tenantId, AIAgentRunStatus.Queued);
        await SeedAsync(factory, tenantId, run);
        var manager = CreateManager(factory, CreateProtector());
        var now = DateTimeOffset.UtcNow;
        var lease = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var persisted = await db.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        new AgentRunStateMachine().Transition(
            persisted, AIAgentRunStatus.CancelRequested, now.AddSeconds(1));
        await db.SaveChangesAsync();

        var renewed = await manager.RenewAsync(
            lease!, now.AddSeconds(2), TimeSpan.FromSeconds(30));

        Assert.Null(renewed);
    }

    [Fact]
    public async Task New_claim_after_explicit_requeue_invalidates_the_previous_worker_token()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var run = NewRun(tenantId, AIAgentRunStatus.Queued);
        await SeedAsync(factory, tenantId, run);
        var manager = CreateManager(factory, CreateProtector());
        var now = DateTimeOffset.UtcNow;
        var firstLease = await manager.ClaimNextAsync(
            tenantId, "worker-a", now, TimeSpan.FromSeconds(30));

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var persisted = await db.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        var runLock = await db.AIAgentRunLocks.SingleAsync(x => x.AgentRunId == run.Id);
        runLock.LeaseOwner = null;
        runLock.LeaseExpiresAt = null;
        runLock.Generation++;
        var stateMachine = new AgentRunStateMachine();
        stateMachine.Transition(persisted, AIAgentRunStatus.RequiresIntervention, now.AddSeconds(1));
        stateMachine.Transition(persisted, AIAgentRunStatus.Queued, now.AddSeconds(2));
        await db.SaveChangesAsync();

        var secondLease = await manager.ClaimNextAsync(
            tenantId, "worker-b", now.AddSeconds(3), TimeSpan.FromSeconds(30));
        var staleRenewal = await manager.RenewAsync(
            firstLease!, now.AddSeconds(4), TimeSpan.FromSeconds(30));

        Assert.NotNull(secondLease);
        Assert.Equal(firstLease!.Generation + 2, secondLease.Generation);
        Assert.Null(staleRenewal);
    }

    [Fact]
    public async Task SqlServer_allows_only_one_worker_to_claim_a_queued_run()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var tenantId = Guid.CreateVersion7();
        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"AivonAgentLease_{Guid.CreateVersion7():N}"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        try
        {
            await using (var setup = new TenantDbContext(
                options, tenantId, [new CrmTenantModelContributor()]))
            {
                await setup.Database.MigrateAsync();
                setup.AIAgentRuns.Add(NewRun(tenantId, AIAgentRunStatus.Queued));
                await setup.SaveChangesAsync();
            }

            await using var firstFactory = new SqlServerTenantDbContextFactory(options);
            await using var secondFactory = new SqlServerTenantDbContextFactory(options);
            var firstManager = CreateManager(firstFactory, CreateProtector());
            var secondManager = CreateManager(secondFactory, CreateProtector());
            var now = DateTimeOffset.UtcNow;

            var claims = await Task.WhenAll(
                firstManager.ClaimNextAsync(tenantId, "worker-a", now, TimeSpan.FromSeconds(30)),
                secondManager.ClaimNextAsync(tenantId, "worker-b", now, TimeSpan.FromSeconds(30)));

            var claimedLease = Assert.Single(claims, x => x is not null);
            Assert.NotNull(claimedLease);
            await using var verify = new TenantDbContext(
                options, tenantId, [new CrmTenantModelContributor()]);
            var claimed = await verify.AIAgentRuns.SingleAsync();
            Assert.Equal(AIAgentRunStatus.Running, claimed.Status);
            var claimedLock = await verify.AIAgentRunLocks.SingleAsync(x => x.AgentRunId == claimed.Id);
            Assert.Contains(claimedLock.LeaseOwner, new[] { "worker-a", "worker-b" });
            Assert.Equal(claimedLease!.Generation, claimedLock.Generation);
        }
        finally
        {
            await using var cleanup = new TenantDbContext(
                options, tenantId, [new CrmTenantModelContributor()]);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task Expired_running_lease_requires_intervention_instead_of_blind_requeue()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var run = NewRun(tenantId, AIAgentRunStatus.Running);
        run.StartedAt = now.AddMinutes(-2);
        await SeedAsync(factory, tenantId, run);
        var seedDb = await factory.CreateAsync(tenantId, CancellationToken.None);
        seedDb.AIAgentRunLocks.Add(new AIAgentRunLock
        {
            TenantId = tenantId,
            AgentRunId = run.Id,
            LeaseOwner = "dead-worker",
            LeaseExpiresAt = now.AddSeconds(-1),
            LastHeartbeatAt = now.AddMinutes(-1),
            Generation = 7
        });
        await seedDb.SaveChangesAsync();
        var protector = CreateProtector();
        var manager = CreateManager(factory, protector);

        var recovered = await manager.RecoverExpiredLeasesAsync(tenantId, now);

        Assert.Equal(1, recovered);
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var persisted = await db.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        Assert.Equal(AIAgentRunStatus.RequiresIntervention, persisted.Status);
        Assert.Equal("agent.run.lease-expired", persisted.ErrorCode);
        var recoveredLock = await db.AIAgentRunLocks.SingleAsync(x => x.AgentRunId == run.Id);
        Assert.Null(recoveredLock.LeaseOwner);
        Assert.Null(recoveredLock.LeaseExpiresAt);
        Assert.Equal(8, recoveredLock.Generation);

        var eventRecord = await db.AIAgentRunEvents.SingleAsync(x => x.AgentRunId == run.Id);
        Assert.Equal("RunRequiresIntervention", eventRecord.EventType);
        Assert.Contains("lease-expired",
            protector.Unprotect(tenantId, "run-event", eventRecord.Id, eventRecord.PayloadJson));
    }

    private static AgentRunLeaseManager CreateManager(
        ITenantDbContextFactory factory,
        AgentDataProtector protector) =>
        new(factory, new AgentRunStateMachine(), protector);

    private static AgentDataProtector CreateProtector() =>
        new(new EphemeralDataProtectionProvider());

    private static async Task SeedAsync(
        ITenantDbContextFactory factory,
        Guid tenantId,
        AIAgentRun run)
    {
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIAgentRuns.Add(run);
        await db.SaveChangesAsync();
    }

    private static AIAgentRun NewRun(Guid tenantId, AIAgentRunStatus status) =>
        new()
        {
            TenantId = tenantId,
            ConversationId = Guid.CreateVersion7(),
            TurnId = Guid.CreateVersion7(),
            AgentId = "crm-assistant",
            AgentVersion = "1.0",
            ModelKey = "default",
            InitiatorUserId = Guid.CreateVersion7(),
            Status = status,
            CreatedAt = DateTimeOffset.UtcNow
        };

    private sealed class SqlServerTenantDbContextFactory(
        DbContextOptions<TenantDbContext> options) : ITenantDbContextFactory, IAsyncDisposable
    {
        private readonly Dictionary<Guid, TenantDbContext> _contexts = [];

        public Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_contexts.TryGetValue(tenantId, out var db))
            {
                db = new TenantDbContext(options, tenantId, [new CrmTenantModelContributor()]);
                _contexts.Add(tenantId, db);
            }
            return Task.FromResult(db);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var db in _contexts.Values)
                await db.DisposeAsync();
            _contexts.Clear();
        }
    }

    private sealed class InMemoryTenantDbContextFactory : ITenantDbContextFactory, IDisposable
    {
        private readonly string _databaseName = Guid.CreateVersion7().ToString("N");
        private readonly List<TenantDbContext> _contexts = [];

        public Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var options = new DbContextOptionsBuilder<TenantDbContext>()
                .UseInMemoryDatabase(_databaseName)
                .Options;
            var db = new TenantDbContext(options, tenantId, Array.Empty<ITenantModelContributor>());
            lock (_contexts)
                _contexts.Add(db);
            return Task.FromResult(db);
        }

        public void Dispose()
        {
            lock (_contexts)
            {
                foreach (var context in _contexts)
                    context.Dispose();
                _contexts.Clear();
            }
        }
    }
}
