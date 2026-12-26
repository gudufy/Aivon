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
            Message(tenantId, conversationId, currentTurnId, 3, AIConversationMessageRole.User, "Current request", now));
        await db.SaveChangesAsync();

        var manager = new AgentContextManager(factory, protector);
        var context = await manager.BuildAsync(new AgentContextRequest(
            tenantId, conversationId, ownerId, runId, currentTurnId,
            MaxContextWindowTokens: 4096, MaxOutputTokens: 512));

        Assert.Equal("The customer prefers email.", context.ConversationSummary);
        Assert.Equal("{\"caseId\":\"CASE-42\"}", context.CurrentTaskContextJson);
        Assert.Equal(["Earlier question", "Earlier answer"],
            context.RecentMessages.Select(x => x.Content));
        Assert.Equal([1L, 2L], context.RecentMessages.Select(x => x.Sequence));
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
