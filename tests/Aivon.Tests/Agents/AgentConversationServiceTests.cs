using Aivon.Agents;
using Aivon.Agents.Runtime;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentConversationServiceTests
{
    [Fact]
    public async Task Conversations_and_messages_are_scoped_to_tenant_and_owner()
    {
        var tenantA = Guid.CreateVersion7();
        var tenantB = Guid.CreateVersion7();
        var ownerA = Guid.CreateVersion7();
        var ownerB = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var registry = new AgentDefinitionRegistry([Definition("crm-assistant")]);
        var service = new AgentConversationService(factory, registry, TimeProvider.System);

        var conversation = await service.CreateAsync(
            tenantA, ownerA, "CRM-ASSISTANT", "  Customer support  ");

        Assert.Equal("Customer support", conversation.Title);
        Assert.Single(await service.ListAsync(tenantA, ownerA));
        Assert.Empty(await service.ListAsync(tenantA, ownerB));
        Assert.Empty(await service.ListAsync(tenantB, ownerA));

        var db = await factory.CreateAsync(tenantA, CancellationToken.None);
        db.AIConversationMessages.Add(new AIConversationMessage
        {
            TenantId = tenantA,
            ConversationId = conversation.Id,
            TurnId = Guid.CreateVersion7(),
            Sequence = 1,
            Role = AIConversationMessageRole.User,
            Content = "Find customer A",
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var messages = await service.GetMessagesAsync(
            tenantA, ownerA, conversation.Id);
        Assert.NotNull(messages);
        Assert.Single(messages);
        Assert.Equal("Find customer A", messages[0].Content);

        Assert.Null(await service.GetMessagesAsync(tenantA, ownerB, conversation.Id));
        Assert.Null(await service.GetMessagesAsync(tenantB, ownerA, conversation.Id));
    }

    [Fact]
    public async Task Archive_is_idempotent_and_archived_conversation_remains_listable()
    {
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var service = new AgentConversationService(
            factory, new AgentDefinitionRegistry([Definition("crm-assistant")]), TimeProvider.System);
        var conversation = await service.CreateAsync(tenantId, ownerId, "crm-assistant", null);

        Assert.True(await service.ArchiveAsync(tenantId, ownerId, conversation.Id));
        Assert.True(await service.ArchiveAsync(tenantId, ownerId, conversation.Id));
        Assert.Equal(AIConversationStatus.Archived,
            Assert.Single(await service.ListAsync(tenantId, ownerId)).Status);
    }

    [Fact]
    public async Task Disabled_or_unknown_agent_cannot_create_a_conversation()
    {
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var factory = new InMemoryTenantDbContextFactory();
        var registry = new AgentDefinitionRegistry([
            Definition("disabled-agent") with { IsEnabled = false }
        ]);
        var service = new AgentConversationService(factory, registry, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(tenantId, ownerId, "disabled-agent", null));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(tenantId, ownerId, "missing-agent", null));
    }

    private static AgentDefinition Definition(string id) =>
        new(
            id, id, "Test agent", "1.0", "default", "You are a test agent.",
            Array.Empty<AgentCapabilityBinding>(), new AgentExecutionPolicy());

    private sealed class InMemoryTenantDbContextFactory : ITenantDbContextFactory, IDisposable
    {
        private readonly string _databaseName = Guid.CreateVersion7().ToString("N");
        private readonly Dictionary<Guid, TenantDbContext> _contexts = [];

        public Task<TenantDbContext> CreateAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_contexts.TryGetValue(tenantId, out var db))
            {
                var options = new DbContextOptionsBuilder<TenantDbContext>()
                    .UseInMemoryDatabase(_databaseName)
                    .Options;
                db = new TenantDbContext(options, tenantId, Array.Empty<ITenantModelContributor>());
                _contexts.Add(tenantId, db);
            }
            return Task.FromResult(db);
        }

        public void Dispose()
        {
            foreach (var context in _contexts.Values)
                context.Dispose();
        }
    }
}
