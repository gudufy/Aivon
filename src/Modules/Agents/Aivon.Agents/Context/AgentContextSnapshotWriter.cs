using System.Text.Json;
using Aivon.Agents;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

/// <summary>
/// Persists explicitly produced summaries and structured task state. The service does
/// not invent business facts: callers must supply data they have validated.
/// </summary>
public sealed class AgentContextSnapshotWriter(
    ITenantDbContextFactory tenantDbContextFactory,
    AgentDataProtector dataProtector,
    TimeProvider timeProvider) : IAgentContextSnapshotWriter
{
    public async Task SaveAsync(
        AgentContextSnapshotUpdate update,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(update);
        if (update.TenantId == Guid.Empty ||
            update.ConversationId == Guid.Empty ||
            update.OwnerUserId == Guid.Empty ||
            update.AgentRunId == Guid.Empty ||
            update.LastSummarizedSequence < 0)
            throw new ArgumentException("Context snapshot identifiers and sequence are invalid.", nameof(update));

        if (update.ConversationSummary is { Length: > 32_000 })
            throw new ArgumentException("The conversation summary exceeds the supported size.", nameof(update));
        if (update.LastSummarizedSequence > 0 &&
            string.IsNullOrWhiteSpace(update.ConversationSummary))
            throw new ArgumentException("A non-zero summary watermark requires a conversation summary.", nameof(update));
        if (update.CurrentTaskContextJson is { Length: > 64_000 })
            throw new ArgumentException("The structured task context exceeds the supported size.", nameof(update));
        if (!string.IsNullOrWhiteSpace(update.CurrentTaskContextJson))
        {
            try
            {
                using var taskDocument = JsonDocument.Parse(update.CurrentTaskContextJson);
                if (taskDocument.RootElement.ValueKind != JsonValueKind.Object)
                    throw new ArgumentException("The structured task context must be a JSON object.", nameof(update));
            }
            catch (JsonException exception)
            {
                throw new ArgumentException("The structured task context must be valid JSON.", nameof(update), exception);
            }
        }

        var db = await tenantDbContextFactory.CreateAsync(update.TenantId, cancellationToken);
        if (db.CurrentTenantId != update.TenantId)
            throw new InvalidOperationException("The tenant database context does not match the requested tenant.");

        var conversationExists = await db.AIConversations.AnyAsync(
            x => x.Id == update.ConversationId &&
                 x.OwnerUserId == update.OwnerUserId,
            cancellationToken);
        if (!conversationExists)
            throw new InvalidOperationException("The conversation is not available to the initiating user.");

        var runExists = await db.AIAgentRuns.AnyAsync(
            x => x.Id == update.AgentRunId &&
                 x.ConversationId == update.ConversationId &&
                 x.InitiatorUserId == update.OwnerUserId,
            cancellationToken);
        if (!runExists)
            throw new InvalidOperationException("The AgentRun does not belong to the requested conversation and user.");

        var currentTurnStartSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == update.ConversationId &&
                        x.TurnId == (await db.AIAgentRuns
                            .Where(run => run.Id == update.AgentRunId)
                            .Select(run => run.TurnId)
                            .SingleAsync(cancellationToken)))
            .Select(x => (long?)x.Sequence)
            .MinAsync(cancellationToken);
        if (currentTurnStartSequence is null)
            throw new InvalidOperationException("The current AgentRun turn has no persisted conversation message.");
        if (update.LastSummarizedSequence >= currentTurnStartSequence.Value)
            throw new InvalidOperationException("The summary watermark cannot overlap the active AgentRun turn.");

        var maximumSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == update.ConversationId)
            .Select(x => (long?)x.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        if (update.LastSummarizedSequence > maximumSequence)
            throw new InvalidOperationException("The summary watermark cannot exceed the latest persisted conversation message.");

        var snapshot = await db.AIAgentContextSnapshots.SingleOrDefaultAsync(
            x => x.ConversationId == update.ConversationId,
            cancellationToken);
        if (snapshot is not null &&
            update.LastSummarizedSequence < snapshot.LastSummarizedSequence)
            throw new InvalidOperationException("A context snapshot cannot move its summary watermark backwards.");

        if (snapshot is null)
        {
            snapshot = new Aivon.ControlPlane.Entities.AIAgentContextSnapshot
            {
                TenantId = update.TenantId,
                ConversationId = update.ConversationId,
                UpdatedAt = timeProvider.GetUtcNow()
            };
            db.AIAgentContextSnapshots.Add(snapshot);
        }

        snapshot.ConversationSummaryProtected = string.IsNullOrWhiteSpace(update.ConversationSummary)
            ? null
            : dataProtector.Protect(
                update.TenantId, "context-summary", snapshot.Id, update.ConversationSummary);
        snapshot.CurrentTaskContextProtected = string.IsNullOrWhiteSpace(update.CurrentTaskContextJson)
            ? null
            : dataProtector.Protect(
                update.TenantId, "context-task", snapshot.Id, update.CurrentTaskContextJson);
        snapshot.LastSummarizedSequence = update.LastSummarizedSequence;
        snapshot.UpdatedAt = timeProvider.GetUtcNow();

        await db.SaveChangesAsync(cancellationToken);
    }
}
