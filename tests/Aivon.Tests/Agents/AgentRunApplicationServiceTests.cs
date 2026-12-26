using System.Runtime.CompilerServices;
using Aivon.Agents;
using Aivon.Agents.Runtime;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentRunApplicationServiceTests
{
    [Fact]
    public async Task Run_persists_user_and_assistant_turn_session_and_ordered_events()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var registry = new AgentDefinitionRegistry([Definition("crm-assistant")]);
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var cancellationRegistry = new AgentRunCancellationRegistry();
        var runtime = new SuccessfulAgentRuntime();
        var conversations = new AgentConversationService(factory, registry, TimeProvider.System);
        var conversation = await conversations.CreateAsync(tenantId, userId, "crm-assistant", "CRM");

        var service = new AgentRunApplicationService(
            factory, registry, runtime, protector, cancellationRegistry, new AgentRunStateMachine(), TimeProvider.System);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

        var events = new List<AgentRuntimeEvent>();
        await foreach (var item in service.RunStreamingAsync(
                           tenantId, userId, conversation.Id, "Find customer A", context))
            events.Add(item);

        Assert.Equal(
            [AgentRuntimeEventType.RunStarted, AgentRuntimeEventType.TextDelta,
             AgentRuntimeEventType.MessageCompleted, AgentRuntimeEventType.RunCompleted],
            events.Select(x => x.Type));

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var messages = await db.AIConversationMessages
            .Where(x => x.ConversationId == conversation.Id)
            .OrderBy(x => x.Sequence)
            .ToListAsync();
        Assert.Equal(2, messages.Count);
        Assert.Equal(AIConversationMessageRole.User, messages[0].Role);
        Assert.Equal("Find customer A", messages[0].Content);
        Assert.Equal(AIConversationMessageRole.Assistant, messages[1].Role);
        Assert.Equal("Customer A was found.", messages[1].Content);

        var run = await db.AIAgentRuns.SingleAsync(x => x.ConversationId == conversation.Id);
        Assert.Equal(AIAgentRunStatus.Succeeded, run.Status);
        Assert.NotNull(run.CompletedAt);
        Assert.Equal(2, run.LastEventSequence);

        var session = await db.AIAgentSessions.SingleAsync(x => x.ConversationId == conversation.Id);
        Assert.NotEqual("{\"secret\":\"session-state\"}", session.SessionStateJson);
        Assert.Equal(
            "{\"secret\":\"session-state\"}",
            protector.Unprotect(tenantId, "session-state", session.Id, session.SessionStateJson));

        var persistedEvents = await db.AIAgentRunEvents
            .Where(x => x.AgentRunId == run.Id)
            .OrderBy(x => x.Sequence)
            .ToListAsync();
        Assert.Equal(2, persistedEvents.Count);
        Assert.Equal(1, persistedEvents[0].Sequence);
        Assert.Equal("RunStarted", persistedEvents[0].EventType);
        Assert.Equal(2, persistedEvents[1].Sequence);
        Assert.Equal("RunCompleted", persistedEvents[1].EventType);
        Assert.DoesNotContain("session-state", persistedEvents[1].PayloadJson);
    }

    [Fact]
    public async Task Disconnecting_after_run_start_marks_the_run_cancelled()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var registry = new AgentDefinitionRegistry([Definition("crm-assistant")]);
        var service = new AgentRunApplicationService(
            factory, registry, new SuccessfulAgentRuntime(),
            new AgentDataProtector(new EphemeralDataProtectionProvider()),
            new AgentRunCancellationRegistry(), new AgentRunStateMachine(), TimeProvider.System);
        var conversation = await new AgentConversationService(
            factory, registry, TimeProvider.System).CreateAsync(
                tenantId, userId, "crm-assistant", null);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var enumerator = service.RunStreamingAsync(
            tenantId, userId, conversation.Id, "Start a task", context).GetAsyncEnumerator();

        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(AgentRuntimeEventType.RunStarted, enumerator.Current.Type);
        await enumerator.DisposeAsync();

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.ConversationId == conversation.Id);
        Assert.Equal(AIAgentRunStatus.Cancelled, run.Status);
        Assert.Equal("agent.run.abandoned", run.ErrorCode);
    }

    [Fact]
    public async Task Cancellation_of_leased_worker_run_remains_cancel_requested_until_worker_finalizes()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var stateMachine = new AgentRunStateMachine();
        var now = DateTimeOffset.UtcNow;
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "crm-assistant",
            AgentVersion = "1.0",
            ModelKey = "default",
            InitiatorUserId = userId,
            Status = AIAgentRunStatus.Running,
            CreatedAt = now,
            StartedAt = now
        };
        db.AIAgentRuns.Add(run);
        db.AIAgentRunLocks.Add(new AIAgentRunLock
        {
            TenantId = tenantId,
            AgentRunId = runId,
            AgentRun = run,
            LeaseOwner = "background-worker",
            LeaseExpiresAt = now.AddMinutes(1),
            LastHeartbeatAt = now,
            Generation = 2
        });
        await db.SaveChangesAsync();

        var service = new AgentRunApplicationService(
            factory,
            new AgentDefinitionRegistry([Definition("crm-assistant")]),
            new SuccessfulAgentRuntime(),
            protector,
            new AgentRunCancellationRegistry(),
            stateMachine,
            TimeProvider.System);

        Assert.True(await service.CancelAsync(tenantId, userId, runId));
        Assert.True(await service.CancelAsync(tenantId, userId, runId));

        var persisted = await (await factory.CreateAsync(tenantId, CancellationToken.None))
            .AIAgentRuns.SingleAsync(x => x.Id == runId);
        Assert.Equal(AIAgentRunStatus.CancelRequested, persisted.Status);
        var leaseManager = new AgentRunLeaseManager(factory, stateMachine, protector);
        var renewal = await leaseManager.RenewAsync(
            new AgentRunLease(tenantId, runId, "background-worker", 2, now.AddMinutes(1)),
            now.AddSeconds(1),
            TimeSpan.FromSeconds(30));
        Assert.Null(renewal);
    }

    [Fact]
    public async Task Subsequent_turn_restores_the_encrypted_agent_session()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var registry = new AgentDefinitionRegistry([Definition("crm-assistant")]);
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var runtime = new StatefulAgentRuntime();
        var conversations = new AgentConversationService(factory, registry, TimeProvider.System);
        var conversation = await conversations.CreateAsync(tenantId, userId, "crm-assistant", "CRM");
        var service = new AgentRunApplicationService(
            factory, registry, runtime, protector,
            new AgentRunCancellationRegistry(), new AgentRunStateMachine(), TimeProvider.System);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

        await foreach (var _ in service.RunStreamingAsync(
                           tenantId, userId, conversation.Id, "First turn", context)) { }
        await foreach (var _ in service.RunStreamingAsync(
                           tenantId, userId, conversation.Id, "Second turn", context)) { }

        Assert.Equal(new string?[] { null, "{\"turn\":1}" }, runtime.ObservedSessionStates);
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        Assert.Equal(2, await db.AIAgentRuns.CountAsync(x => x.ConversationId == conversation.Id));
        Assert.Single(await db.AIAgentSessions.Where(x => x.ConversationId == conversation.Id).ToListAsync());
        Assert.Equal(4, await db.AIConversationMessages.CountAsync(x => x.ConversationId == conversation.Id));
    }

    [Fact]
    public async Task Cancellation_is_persisted_and_signalled_to_the_active_runtime()
    {
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var registry = new AgentDefinitionRegistry([Definition("crm-assistant")]);
        var cancellationRegistry = new AgentRunCancellationRegistry();
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var conversations = new AgentConversationService(factory, registry, TimeProvider.System);
        var conversation = await conversations.CreateAsync(tenantId, userId, "crm-assistant", null);
        var service = new AgentRunApplicationService(
            factory, registry, new BlockingAgentRuntime(), protector,
            cancellationRegistry, new AgentRunStateMachine(), TimeProvider.System);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

        await using var enumerator = service.RunStreamingAsync(
            tenantId, userId, conversation.Id, "Do a long task", context)
            .GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync());
        Assert.Equal(AgentRuntimeEventType.RunStarted, enumerator.Current.Type);

        var run = await factory.CreateAsync(tenantId, CancellationToken.None);
        var runId = await run.AIAgentRuns
            .Where(x => x.ConversationId == conversation.Id)
            .Select(x => x.Id)
            .SingleAsync();

        Assert.True(await service.CancelAsync(tenantId, userId, runId));
        var remaining = new List<AgentRuntimeEvent>();
        while (await enumerator.MoveNextAsync())
            remaining.Add(enumerator.Current);

        Assert.Contains(remaining, x =>
            x.Type == AgentRuntimeEventType.RunFailed &&
            x.ErrorCode == "agent.run.cancelled");

        var persisted = await (await factory.CreateAsync(tenantId, CancellationToken.None))
            .AIAgentRuns.SingleAsync(x => x.Id == runId);
        Assert.Equal(AIAgentRunStatus.Cancelled, persisted.Status);
        Assert.NotNull(persisted.CancellationRequestedAt);
    }

    private static AgentDefinition Definition(string id) =>
        new(
            id, id, "Test agent", "1.0", "default", "You are a test agent.",
            Array.Empty<AgentCapabilityBinding>(), new AgentExecutionPolicy());

    private sealed class SuccessfulAgentRuntime : IAgentRuntime
    {
        public async IAsyncEnumerable<AgentRuntimeEvent> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new AgentRuntimeEvent(AgentRuntimeEventType.RunStarted);
            yield return new AgentRuntimeEvent(AgentRuntimeEventType.TextDelta, "Customer A ");
            yield return new AgentRuntimeEvent(
                AgentRuntimeEventType.MessageCompleted, "Customer A was found.");
            yield return new AgentRuntimeEvent(
                AgentRuntimeEventType.RunCompleted,
                SessionStateJson: "{\"secret\":\"session-state\"}");
        }
    }

    private sealed class StatefulAgentRuntime : IAgentRuntime
    {
        public List<string?> ObservedSessionStates { get; } = [];

        public async IAsyncEnumerable<AgentRuntimeEvent> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            ObservedSessionStates.Add(request.SessionStateJson);
            var turn = request.SessionStateJson is null ? 1 : 2;
            yield return new AgentRuntimeEvent(AgentRuntimeEventType.TextDelta, $"Turn {turn}");
            yield return new AgentRuntimeEvent(AgentRuntimeEventType.RunCompleted,
                SessionStateJson: $"{{\"turn\":{turn}}}");
        }
    }

    private sealed class BlockingAgentRuntime : IAgentRuntime
    {
        public async IAsyncEnumerable<AgentRuntimeEvent> RunStreamingAsync(
            AgentRunRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            yield break;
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
