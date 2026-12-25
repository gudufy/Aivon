using System.Collections.Concurrent;
using Aivon.ControlPlane.Events;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Aivon.Tests.Events;

public sealed class OutboxDispatcherSqlServerTests
{
    [Fact]
    public async Task Dispatcher_claims_publishes_retries_and_respects_tenant_filter()
    {
        var baseConnection = Environment.GetEnvironmentVariable("AIVON_TENANT_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(baseConnection))
            return;

        var connection = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = "AivonOutboxIntegration"
        }.ConnectionString;
        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly("Aivon.Migrations.Tenant"))
            .Options;

        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var firstId = Guid.CreateVersion7();
        var secondId = Guid.CreateVersion7();
        var retryId = Guid.CreateVersion7();
        var otherTenantId = Guid.CreateVersion7();

        await using (var dbA = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
        {
            await dbA.Database.MigrateAsync();
            dbA.OutboxMessages.AddRange(
                NewMessage(firstId, tenantA),
                NewMessage(secondId, tenantA),
                NewMessage(retryId, tenantA, leaseExpiresAt: DateTimeOffset.UtcNow.AddMinutes(-1)));
            await dbA.SaveChangesAsync();
        }

        await using (var dbB = new TenantDbContext(options, tenantB, [new CrmTenantModelContributor()]))
        {
            dbB.OutboxMessages.Add(NewMessage(otherTenantId, tenantB));
            await dbB.SaveChangesAsync();
        }

        var firstPublisher = new RecordingOutboxPublisher(retryId);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ILogger<TenantOutboxDispatcher>>(NullLogger<TenantOutboxDispatcher>.Instance);
        services.AddScoped<ITenantDbContextFactory>(_ => new TestTenantDbContextFactory(options));
        services.AddSingleton<IOutboxEventPublisher>(firstPublisher);
        services.AddAivonOutboxDispatching();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        var dispatcher = scope.ServiceProvider.GetRequiredService<IOutboxDispatcher>();
        var firstResult = await dispatcher.DispatchTenantAsync(tenantA, 10, CancellationToken.None);

        Assert.Equal(3, firstResult.ClaimedCount);
        Assert.Equal(2, firstResult.PublishedCount);
        Assert.Equal(1, firstResult.FailedCount);
        Assert.Equal(2, firstPublisher.PublishedIds.Count);

        await using (var dbA = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
        {
            var messages = await dbA.OutboxMessages.OrderBy(x => x.Id).ToListAsync();
            var retry = messages.Single(x => x.Id == retryId);
            Assert.Null(retry.ProcessedAt);
            Assert.Equal(1, retry.Attempts);
            Assert.NotNull(retry.NextAttemptAt);
            Assert.Null(retry.LeaseOwner);
            Assert.NotNull(retry.LastError);

            retry.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await dbA.SaveChangesAsync();
        }

        var retryPublisher = new RecordingOutboxPublisher();
        var retryServices = new ServiceCollection();
        retryServices.AddLogging();
        retryServices.AddSingleton<ILogger<TenantOutboxDispatcher>>(NullLogger<TenantOutboxDispatcher>.Instance);
        retryServices.AddScoped<ITenantDbContextFactory>(_ => new TestTenantDbContextFactory(options));
        retryServices.AddSingleton<IOutboxEventPublisher>(retryPublisher);
        retryServices.AddAivonOutboxDispatching();
        await using var retryProvider = retryServices.BuildServiceProvider();
        await using var retryScope = retryProvider.CreateAsyncScope();
        var retryDispatcher = retryScope.ServiceProvider.GetRequiredService<IOutboxDispatcher>();
        var retryResult = await retryDispatcher.DispatchTenantAsync(tenantA, 10, CancellationToken.None);
        Assert.Equal(1, retryResult.PublishedCount);

        await using (var dbA = new TenantDbContext(options, tenantA, [new CrmTenantModelContributor()]))
        {
            var retry = await dbA.OutboxMessages.SingleAsync(x => x.Id == retryId);
            Assert.NotNull(retry.ProcessedAt);
            Assert.Equal(2, retry.Attempts);
            Assert.Null(retry.NextAttemptAt);
            Assert.Null(retry.LeaseOwner);
            Assert.Null(retry.LastError);
        }

        await using (var dbB = new TenantDbContext(options, tenantB, [new CrmTenantModelContributor()]))
        {
            var otherTenantMessage = await dbB.OutboxMessages.SingleAsync(x => x.Id == otherTenantId);
            Assert.Null(otherTenantMessage.ProcessedAt);
            Assert.Equal(0, otherTenantMessage.Attempts);
        }
    }

    private static OutboxMessage NewMessage(
        Guid id,
        Guid tenantId,
        DateTimeOffset? leaseExpiresAt = null) =>
        new()
        {
            Id = id,
            TenantId = tenantId,
            EventType = "Test.Event.v1",
            PayloadJson = "{\"value\":1}",
            OccurredAt = DateTimeOffset.UtcNow,
            LeaseOwner = leaseExpiresAt is null ? null : Guid.CreateVersion7(),
            LeaseExpiresAt = leaseExpiresAt
        };

    private sealed class RecordingOutboxPublisher(params Guid[] failOnce) : IOutboxEventPublisher
    {
        private readonly ConcurrentDictionary<Guid, int> _calls = new();
        private readonly HashSet<Guid> _failOnce = failOnce.ToHashSet();
        private readonly ConcurrentBag<Guid> _published = [];

        public IReadOnlyCollection<Guid> PublishedIds => _published.ToArray();

        public ValueTask PublishAsync(OutboxEvent message, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attempt = _calls.AddOrUpdate(message.Id, 1, (_, current) => current + 1);
            if (_failOnce.Contains(message.Id) && attempt == 1)
                throw new InvalidOperationException("Simulated publisher outage.");

            _published.Add(message.Id);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestTenantDbContextFactory(DbContextOptions<TenantDbContext> options)
        : ITenantDbContextFactory, IAsyncDisposable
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
}
