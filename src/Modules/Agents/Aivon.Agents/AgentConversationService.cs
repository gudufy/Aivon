using Aivon.Agents;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

public sealed record AgentConversationSummary(
    Guid Id,
    string AgentId,
    string? Title,
    AIConversationStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? LastMessageAt);

public sealed record AgentConversationMessage(
    Guid Id,
    Guid TurnId,
    long Sequence,
    AIConversationMessageRole Role,
    AIConversationContentType ContentType,
    string Content,
    string? MetadataJson,
    DateTimeOffset CreatedAt);

public sealed class AgentConversationService(
    ITenantDbContextFactory tenantDbContextFactory,
    IAgentRegistry agentRegistry,
    TimeProvider timeProvider)
{
    public async Task<AgentConversationSummary> CreateAsync(
        Guid tenantId,
        Guid ownerUserId,
        string agentId,
        string? title,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (ownerUserId == Guid.Empty)
            throw new ArgumentException("Owner user ID cannot be empty.", nameof(ownerUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(agentId);

        var definition = agentRegistry.Get(agentId)
            ?? throw new InvalidOperationException($"Agent '{agentId}' is not registered.");
        if (!definition.IsEnabled)
            throw new InvalidOperationException($"Agent '{agentId}' is disabled.");

        var now = timeProvider.GetUtcNow();
        var conversation = new AIConversation
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            OwnerUserId = ownerUserId,
            AgentId = definition.Id,
            Title = NormalizeTitle(title),
            Status = AIConversationStatus.Active,
            CreatedAt = now,
            UpdatedAt = now
        };

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        db.AIConversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return ToSummary(conversation);
    }

    public async Task<AgentConversationSummary?> GetAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || conversationId == Guid.Empty)
            return null;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var conversation = await db.AIConversations.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == conversationId &&
                 x.OwnerUserId == ownerUserId &&
                 x.Status != AIConversationStatus.Deleted,
            cancellationToken);
        return conversation is null ? null : ToSummary(conversation);
    }

    public async Task<IReadOnlyList<AgentConversationSummary>> ListAsync(
        Guid tenantId,
        Guid ownerUserId,
        int pageSize = 30,
        DateTimeOffset? before = null,
        string? agentId = null,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty)
            return [];

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var query = db.AIConversations.AsNoTracking()
            .Where(x => x.OwnerUserId == ownerUserId && x.Status != AIConversationStatus.Deleted);
        if (!string.IsNullOrWhiteSpace(agentId))
            query = query.Where(x => x.AgentId == agentId);
        if (before is not null)
            query = query.Where(x => x.UpdatedAt < before.Value);

        var conversations = await query
            .OrderByDescending(x => x.UpdatedAt)
            .ThenByDescending(x => x.Id)
            .Take(Math.Clamp(pageSize, 1, 100))
            .ToListAsync(cancellationToken);
        return conversations.Select(ToSummary).ToArray();
    }

    public async Task<IReadOnlyList<AgentConversationMessage>?> GetMessagesAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid conversationId,
        long afterSequence = 0,
        int pageSize = 100,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || conversationId == Guid.Empty)
            return null;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var owned = await db.AIConversations.AsNoTracking().AnyAsync(
            x => x.Id == conversationId &&
                 x.OwnerUserId == ownerUserId &&
                 x.Status != AIConversationStatus.Deleted,
            cancellationToken);
        if (!owned)
            return null;

        var messages = await db.AIConversationMessages.AsNoTracking()
            .Where(x => x.ConversationId == conversationId && x.Sequence > afterSequence)
            .OrderBy(x => x.Sequence)
            .Take(Math.Clamp(pageSize, 1, 500))
            .Select(x => new AgentConversationMessage(
                x.Id, x.TurnId, x.Sequence, x.Role, x.ContentType,
                x.Content, x.MetadataJson, x.CreatedAt))
            .ToListAsync(cancellationToken);
        return messages;
    }

    public async Task<bool> ArchiveAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || conversationId == Guid.Empty)
            return false;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var conversation = await db.AIConversations.SingleOrDefaultAsync(
            x => x.Id == conversationId && x.OwnerUserId == ownerUserId,
            cancellationToken);
        if (conversation is null || conversation.Status == AIConversationStatus.Deleted)
            return false;

        if (conversation.Status != AIConversationStatus.Archived)
        {
            var now = timeProvider.GetUtcNow();
            conversation.Status = AIConversationStatus.Archived;
            conversation.ArchivedAt = now;
            conversation.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        return true;
    }

    private static AgentConversationSummary ToSummary(AIConversation conversation) =>
        new(
            conversation.Id,
            conversation.AgentId,
            conversation.Title,
            conversation.Status,
            conversation.CreatedAt,
            conversation.UpdatedAt,
            conversation.LastMessageAt);

    private static string? NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;
        var normalized = title.Trim();
        return normalized.Length <= 300 ? normalized : normalized[..300];
    }
}
