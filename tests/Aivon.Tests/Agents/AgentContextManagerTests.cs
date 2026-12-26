using Aivon.Agents;
using Aivon.Agents.Runtime;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentContextManagerTests
{
    [Fact]
    public async Task BuildAsync_loads_encrypted_snapshot_and_recent_history_without_current_turn()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var currentTurnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var snapshotId = Guid.CreateVersion7();
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);

        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = currentTurnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        db.AIAgentContextSnapshots.Add(new AIAgentContextSnapshot
        {
            Id = snapshotId,
            TenantId = tenantId,
            ConversationId = conversationId,
            ConversationSummaryProtected = protector.Protect(
                tenantId, "context-summary", snapshotId, "The customer prefers email."),
            CurrentTaskContextProtected = protector.Protect(
                tenantId, "context-task", snapshotId, "{\"caseId\":\"CASE-42\"}"),
            LastSummarizedSequence = 1,
            UpdatedAt = now
        });
        db.AIConversationMessages.AddRange(
            Message(tenantId, conversationId, Guid.CreateVersion7(), 1, AIConversationMessageRole.User, "Earlier question", now),
            Message(tenantId, conversationId, Guid.CreateVersion7(), 2, AIConversationMessageRole.Assistant, "Earlier answer", now),
            Message(tenantId, conversationId, currentTurnId, 3, AIConversationMessageRole.User, "Current request", now),
            Message(tenantId, conversationId, Guid.CreateVersion7(), 4, AIConversationMessageRole.User, "Future concurrent turn", now));
        await db.SaveChangesAsync();

        var manager = new AgentContextManager(factory, protector);
        var context = await manager.BuildAsync(new AgentContextRequest(
            tenantId, conversationId, ownerId, runId, currentTurnId,
            MaxContextWindowTokens: 4096, MaxOutputTokens: 512));

        Assert.Equal("The customer prefers email.", context.ConversationSummary);
        Assert.Equal("{\"caseId\":\"CASE-42\"}", context.CurrentTaskContextJson);
        Assert.Equal(["Earlier answer"],
            context.RecentMessages.Select(x => x.Content));
        Assert.Equal([2L], context.RecentMessages.Select(x => x.Sequence));
        Assert.True(context.EstimatedTokenCount > 0);
    }

    [Fact]
    public async Task BuildAsync_rejects_conversation_owned_by_another_user()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var otherUserId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        await db.SaveChangesAsync();

        var manager = new AgentContextManager(
            factory, new AgentDataProtector(new EphemeralDataProtectionProvider()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.BuildAsync(
            new AgentContextRequest(
                tenantId, conversationId, otherUserId, runId, turnId,
                MaxContextWindowTokens: 4096, MaxOutputTokens: 512)));
    }

    [Fact]
    public async Task SnapshotWriter_persists_encrypted_summary_and_structured_task_context()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        db.AIConversationMessages.AddRange(
            Message(tenantId, conversationId, Guid.CreateVersion7(), 1,
                AIConversationMessageRole.User, "Earlier request", now),
            Message(tenantId, conversationId, turnId, 2,
                AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var writer = new AgentContextSnapshotWriter(factory, protector, TimeProvider.System);
        await writer.SaveAsync(new AgentContextSnapshotUpdate(
            tenantId, conversationId, ownerId, runId,
            "Customer asked for a renewal quote.",
            "{\"quoteId\":\"Q-100\",\"status\":\"Draft\"}",
            LastSummarizedSequence: 1));

        var persisted = await db.AIAgentContextSnapshots.SingleAsync(
            x => x.ConversationId == conversationId);
        Assert.NotEqual("Customer asked for a renewal quote.", persisted.ConversationSummaryProtected);
        Assert.Equal("Customer asked for a renewal quote.",
            protector.Unprotect(tenantId, "context-summary", persisted.Id,
                persisted.ConversationSummaryProtected!));
        Assert.Equal("{\"quoteId\":\"Q-100\",\"status\":\"Draft\"}",
            protector.Unprotect(tenantId, "context-task", persisted.Id,
                persisted.CurrentTaskContextProtected!));
        Assert.Equal(1, persisted.LastSummarizedSequence);
    }

    [Fact]
    public async Task SnapshotWriter_rejects_a_watermark_that_overlaps_active_turn()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        db.AIConversationMessages.Add(Message(
            tenantId, conversationId, turnId, 1,
            AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var writer = new AgentContextSnapshotWriter(
            factory,
            new AgentDataProtector(new EphemeralDataProtectionProvider()),
            TimeProvider.System);
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.SaveAsync(
            new AgentContextSnapshotUpdate(
                tenantId, conversationId, ownerId, runId,
                "A summary", null, LastSummarizedSequence: 1)));
    }

    [Fact]
    public async Task BuildAsync_rejects_fixed_prompt_that_exceeds_context_budget()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        db.AIConversationMessages.Add(Message(
            tenantId, conversationId, turnId, 1,
            AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var manager = new AgentContextManager(
            factory, new AgentDataProtector(new EphemeralDataProtectionProvider()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.BuildAsync(
            new AgentContextRequest(
                tenantId, conversationId, ownerId, runId, turnId,
                MaxContextWindowTokens: 2048,
                MaxOutputTokens: 1500,
                AgentInstructions: new string('a', 3000),
                CurrentUserMessage: "Current request")));
    }

    [Fact]
    public async Task BuildAsync_reduces_older_history_and_persists_summary_before_active_turn()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        for (var sequence = 1; sequence <= 40; sequence++)
        {
            db.AIConversationMessages.Add(Message(
                tenantId, conversationId, Guid.CreateVersion7(), sequence,
                sequence % 2 == 0 ? AIConversationMessageRole.Assistant : AIConversationMessageRole.User,
                new string((char)('a' + sequence % 20), 120),
                now));
        }
        db.AIConversationMessages.Add(Message(
            tenantId, conversationId, turnId, 41,
            AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var reducer = new StubAgentContextReducer("Compressed summary retaining prior decisions.");
        var writer = new AgentContextSnapshotWriter(factory, protector, TimeProvider.System);
        var manager = new AgentContextManager(factory, protector, reducer, writer);

        var context = await manager.BuildAsync(new AgentContextRequest(
            tenantId, conversationId, ownerId, runId, turnId,
            MaxContextWindowTokens: 2048,
            MaxOutputTokens: 512,
            AgentInstructions: "Follow the configured agent policy.",
            CurrentUserMessage: "Current request",
            ModelKey: "default",
            MaxModelCalls: 4,
            MaxSteps: 12));

        Assert.Equal("Compressed summary retaining prior decisions.", context.ConversationSummary);
        Assert.True(context.LastIncludedMessageSequence >= 1);
        Assert.True(context.LastIncludedMessageSequence < 41);
        Assert.Equal(1, context.ModelCallsConsumed);
        Assert.Equal(1, context.StepsConsumed);
        Assert.NotEmpty(context.RecentMessages);

        var persisted = await db.AIAgentContextSnapshots.SingleAsync(
            x => x.ConversationId == conversationId);
        Assert.True(persisted.LastSummarizedSequence > 0);
        Assert.True(persisted.LastSummarizedSequence < 41);
        Assert.All(context.RecentMessages,
            message => Assert.True(message.Sequence > persisted.LastSummarizedSequence));
        Assert.Equal(context.ConversationSummary,
            protector.Unprotect(tenantId, "context-summary", persisted.Id,
                persisted.ConversationSummaryProtected!));
    }

    [Fact]
    public async Task SnapshotWriter_updates_an_existing_summary_and_preserves_its_watermark()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var snapshotId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        db.AIAgentContextSnapshots.Add(new AIAgentContextSnapshot
        {
            Id = snapshotId,
            TenantId = tenantId,
            ConversationId = conversationId,
            ConversationSummaryProtected = protector.Protect(
                tenantId, "context-summary", snapshotId, "Old summary."),
            LastSummarizedSequence = 1,
            UpdatedAt = now
        });
        db.AIConversationMessages.AddRange(
            Message(tenantId, conversationId, Guid.CreateVersion7(), 1,
                AIConversationMessageRole.User, "Earlier request", now),
            Message(tenantId, conversationId, turnId, 2,
                AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var writer = new AgentContextSnapshotWriter(factory, protector, TimeProvider.System);
        await writer.SaveAsync(new AgentContextSnapshotUpdate(
            tenantId, conversationId, ownerId, runId,
            "Updated summary.", null, LastSummarizedSequence: 1));

        // The writer uses a separate DbContext. Avoid asserting against the stale
        // tracked snapshot instance held by the arrange context.
        var persisted = await db.AIAgentContextSnapshots.AsNoTracking().SingleAsync(
            x => x.ConversationId == conversationId);
        Assert.Equal(1, persisted.LastSummarizedSequence);
        Assert.Equal("Updated summary.",
            protector.Unprotect(tenantId, "context-summary", persisted.Id,
                persisted.ConversationSummaryProtected!));
    }

    [Fact]
    public async Task BuildAsync_compacts_an_existing_summary_that_exceeds_the_context_budget()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var turnId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        var snapshotId = Guid.CreateVersion7();
        var protector = new AgentDataProtector(new EphemeralDataProtectionProvider());
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = ownerId,
            AgentId = "test-agent",
            CreatedAt = now,
            UpdatedAt = now
        });
        db.AIAgentRuns.Add(new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentId = "test-agent",
            AgentVersion = "1",
            ModelKey = "default",
            InitiatorUserId = ownerId,
            CreatedAt = now,
            Status = AIAgentRunStatus.Running
        });
        db.AIAgentContextSnapshots.Add(new AIAgentContextSnapshot
        {
            Id = snapshotId,
            TenantId = tenantId,
            ConversationId = conversationId,
            ConversationSummaryProtected = protector.Protect(
                tenantId, "context-summary", snapshotId, new string('中', 10_000)),
            LastSummarizedSequence = 1,
            UpdatedAt = now
        });
        db.AIConversationMessages.AddRange(
            Message(tenantId, conversationId, Guid.CreateVersion7(), 2,
                AIConversationMessageRole.Assistant, "Recent answer", now),
            Message(tenantId, conversationId, turnId, 3,
                AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var reducer = new StubAgentContextReducer("Short compacted summary.");
        var writer = new StubAgentContextSnapshotWriter();
        var manager = new AgentContextManager(factory, protector, reducer, writer);

        var context = await manager.BuildAsync(new AgentContextRequest(
            tenantId, conversationId, ownerId, runId, turnId,
            MaxContextWindowTokens: 2048,
            MaxOutputTokens: 512,
            CurrentUserMessage: "Current request",
            ModelKey: "default",
            MaxModelCalls: 3,
            MaxSteps: 8));

        Assert.Equal(1, reducer.CallCount);
        Assert.Equal("Short compacted summary.", context.ConversationSummary);
        Assert.Equal(1, context.ModelCallsConsumed);
        Assert.Equal("Short compacted summary.", writer.LastUpdate?.ConversationSummary);
        Assert.Equal(1, writer.LastUpdate?.LastSummarizedSequence);
    }

    [Fact]
    public void ExecutionBudget_reserves_calls_and_steps_consumed_by_context_reduction()
    {
        var budget = new AgentExecutionBudget(
            new AgentExecutionPolicy(MaxModelCalls: 2, MaxSteps: 2),
            initialModelCalls: 1,
            initialSteps: 1);

        budget.ConsumeModelCall();

        Assert.Equal(2, budget.ModelCalls);
        Assert.Equal(2, budget.Steps);
        Assert.Throws<AgentExecutionBudgetExceededException>(budget.ConsumeModelCall);
    }

    private static AIConversationMessage Message(
        Guid tenantId,
        Guid conversationId,
        Guid turnId,
        long sequence,
        AIConversationMessageRole role,
        string content,
        DateTimeOffset now) => new()
    {
        TenantId = tenantId,
        ConversationId = conversationId,
        TurnId = turnId,
        Sequence = sequence,
        Role = role,
        Content = content,
        CreatedAt = now
    };

    private sealed class StubAgentContextSnapshotWriter : IAgentContextSnapshotWriter
    {
        public AgentContextSnapshotUpdate? LastUpdate { get; private set; }

        public Task SaveAsync(
            AgentContextSnapshotUpdate update,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastUpdate = update;
            return Task.CompletedTask;
        }
    }

    private sealed class StubAgentContextReducer(string summary) : IAgentContextReducer
    {
        public int CallCount { get; private set; }

        public Task<string?> ReduceAsync(
            AgentContextReductionRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            Assert.True(request.Messages.Count > 0 || !string.IsNullOrWhiteSpace(request.ExistingSummary));
            Assert.Equal("default", request.ModelKey);
            return Task.FromResult<string?>(summary);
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
