using Aivon.Agents;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

/// <summary>
/// Builds a tenant- and owner-validated context window from application conversation
/// records and the separate encrypted context snapshot. It never treats summaries as
/// authoritative business data or MAF session state as editable conversation history.
/// </summary>
public sealed class AgentContextManager(
    ITenantDbContextFactory tenantDbContextFactory,
    AgentDataProtector dataProtector) : IAgentContextManager
{
    private const int DefaultContextWindowTokens = 8192;
    private const int SafetyReserveTokens = 1024;
    private const int MaximumRecentMessages = 1000;

    public async Task<AgentContext> BuildAsync(
        AgentContextRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.TenantId == Guid.Empty ||
            request.ConversationId == Guid.Empty ||
            request.OwnerUserId == Guid.Empty ||
            request.AgentRunId == Guid.Empty ||
            request.TurnId == Guid.Empty)
            throw new ArgumentException("Agent context identifiers must be non-empty.", nameof(request));

        var db = await tenantDbContextFactory.CreateAsync(request.TenantId, cancellationToken);
        if (db.CurrentTenantId != request.TenantId)
            throw new InvalidOperationException("The tenant database context does not match the requested tenant.");

        var conversationExists = await db.AIConversations.AsNoTracking().AnyAsync(
            x => x.Id == request.ConversationId &&
                 x.OwnerUserId == request.OwnerUserId,
            cancellationToken);
        if (!conversationExists)
            throw new InvalidOperationException("The conversation is not available to the initiating user.");

        var runExists = await db.AIAgentRuns.AsNoTracking().AnyAsync(
            x => x.Id == request.AgentRunId &&
                 x.ConversationId == request.ConversationId &&
                 x.InitiatorUserId == request.OwnerUserId,
            cancellationToken);
        if (!runExists)
            throw new InvalidOperationException("The AgentRun does not belong to the requested conversation and user.");

        var snapshot = await db.AIAgentContextSnapshots.AsNoTracking().SingleOrDefaultAsync(
            x => x.ConversationId == request.ConversationId,
            cancellationToken);

        string? summary = null;
        string? taskContext = null;
        if (snapshot is not null)
        {
            if (!string.IsNullOrWhiteSpace(snapshot.ConversationSummaryProtected))
                summary = dataProtector.Unprotect(
                    request.TenantId, "context-summary", snapshot.Id,
                    snapshot.ConversationSummaryProtected);
            if (!string.IsNullOrWhiteSpace(snapshot.CurrentTaskContextProtected))
                taskContext = dataProtector.Unprotect(
                    request.TenantId, "context-task", snapshot.Id,
                    snapshot.CurrentTaskContextProtected);
        }

        var summaryWatermark = snapshot?.LastSummarizedSequence ?? 0;
        if (summaryWatermark > 0 && string.IsNullOrWhiteSpace(summary))
            throw new InvalidOperationException("The context snapshot summary is missing for its persisted history watermark.");

        var currentTurnStartSequence = await db.AIConversationMessages.AsNoTracking()
            .Where(x => x.ConversationId == request.ConversationId &&
                        x.TurnId == request.TurnId)
            .Select(x => (long?)x.Sequence)
            .MinAsync(cancellationToken);
        if (currentTurnStartSequence is null)
            throw new InvalidOperationException("The current AgentRun turn has no persisted conversation message.");
        if (summaryWatermark >= currentTurnStartSequence.Value)
            throw new InvalidOperationException("The context summary watermark overlaps the active turn.");

        var contextWindow = Math.Clamp(
            request.MaxContextWindowTokens ?? DefaultContextWindowTokens,
            2048, 1_000_000);
        var outputReserve = Math.Clamp(request.MaxOutputTokens, 256, contextWindow - 512);
        var availableTokens = Math.Max(512, contextWindow - outputReserve - SafetyReserveTokens);
        var summaryTokens = EstimateTokens(summary);
        var taskTokens = EstimateTokens(taskContext);
        var instructionTokens = EstimateTokens(request.AgentInstructions);
        var currentMessageTokens = EstimateTokens(request.CurrentUserMessage);
        var capabilityTokens = EstimateTokens(request.AvailableCapabilities is null
            ? null : string.Join(",", request.AvailableCapabilities));
        var fixedTokens = summaryTokens + taskTokens + instructionTokens +
                          currentMessageTokens + capabilityTokens;
        if (fixedTokens > availableTokens)
            throw new InvalidOperationException(
                "The persisted summary, task context and fixed prompt exceed the configured Agent context budget; reduce the snapshot before retrying.");

        var remainingTokens = availableTokens - fixedTokens;

        // Fetch a bounded candidate set, then trim oldest messages against the dynamic
        // token budget. The estimator is deliberately conservative, not a tokenizer.
        var candidates = await db.AIConversationMessages.AsNoTracking()
            .Where(x => x.ConversationId == request.ConversationId &&
                        x.Sequence > summaryWatermark &&
                        x.Sequence < currentTurnStartSequence.Value &&
                        (x.Role == Aivon.ControlPlane.Entities.AIConversationMessageRole.User ||
                         x.Role == Aivon.ControlPlane.Entities.AIConversationMessageRole.Assistant))
            .OrderByDescending(x => x.Sequence)
            .Take(MaximumRecentMessages)
            .Select(x => new { x.Role, x.Content, x.Sequence })
            .ToListAsync(cancellationToken);

        var selected = new List<AgentContextMessage>();
        var usedTokens = 0;
        foreach (var message in candidates)
        {
            var cost = EstimateTokens(message.Content) + 8;
            if (cost > remainingTokens - usedTokens)
                break;

            selected.Add(new AgentContextMessage(
                message.Role.ToString().ToLowerInvariant(),
                message.Content,
                message.Sequence));
            usedTokens += cost;
        }

        selected.Reverse();
        return new AgentContext(
            summary,
            taskContext,
            selected,
            Math.Max(snapshot?.LastSummarizedSequence ?? 0,
                selected.Count == 0 ? 0 : selected[^1].Sequence),
            fixedTokens + usedTokens,
            AvailableCapabilities: request.AvailableCapabilities);
    }

    private static int EstimateTokens(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return 0;

        // Count non-ASCII runes conservatively as one token each and ASCII word
        // runs at four characters per token. This is a budget heuristic, not a
        // provider tokenizer; provider-reported counts remain the source of truth.
        var estimated = 0;
        var asciiWordCharacters = 0;
        foreach (var character in value)
        {
            if (character <= 0x7f && char.IsLetterOrDigit(character))
            {
                asciiWordCharacters++;
                continue;
            }

            estimated += (asciiWordCharacters + 3) / 4;
            asciiWordCharacters = 0;
            estimated++;
        }

        estimated += (asciiWordCharacters + 3) / 4;
        return Math.Max(1, estimated);
    }
}
