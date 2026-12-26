using Aivon.Agents;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aivon.Agents.Runtime;

/// <summary>
/// Builds a tenant- and owner-validated context window from application conversation
/// records and the separate encrypted context snapshot. It never treats summaries as
/// authoritative business data or MAF session state as editable conversation history.
/// </summary>
public sealed class AgentContextManager(
    ITenantDbContextFactory tenantDbContextFactory,
    AgentDataProtector dataProtector,
    IAgentContextReducer? contextReducer = null,
    IAgentContextSnapshotWriter? snapshotWriter = null,
    ILogger<AgentContextManager>? logger = null) : IAgentContextManager
{
    private const int DefaultContextWindowTokens = 8192;
    private const int SafetyReserveTokens = 1024;
    private const int MaximumRecentMessages = 1000;
    private const int MaximumMessagesPerReduction = 500;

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
        var taskTokens = EstimateTokens(taskContext);
        var instructionTokens = EstimateTokens(request.AgentInstructions);
        var currentMessageTokens = EstimateTokens(request.CurrentUserMessage);
        var capabilityTokens = EstimateTokens(request.AvailableCapabilities is null
            ? null : string.Join(",", request.AvailableCapabilities));
        var otherFixedTokens = taskTokens + instructionTokens +
                               currentMessageTokens + capabilityTokens;
        var summaryTokens = EstimateTokens(summary);
        var modelCallsConsumed = 0;
        var stepsConsumed = 0;
        if (summaryTokens + otherFixedTokens > availableTokens)
        {
            var maximumSummaryTokens = Math.Min(
                Math.Clamp(request.MaxOutputTokens, 64, 1024),
                availableTokens - otherFixedTokens - 128);
            if (contextReducer is null ||
                snapshotWriter is null ||
                string.IsNullOrWhiteSpace(request.ModelKey) ||
                request.MaxModelCalls <= 1 ||
                request.MaxSteps <= 1 ||
                maximumSummaryTokens < 64)
                throw new InvalidOperationException(
                    "The persisted summary and fixed prompt exceed the configured Agent context budget.");

            try
            {
                modelCallsConsumed = 1;
                stepsConsumed = 1;
                var compactedSummary = await contextReducer.ReduceAsync(
                    new AgentContextReductionRequest(
                        request.ModelKey, summary, [], maximumSummaryTokens,
                        request.MaxReductionDurationSeconds),
                    cancellationToken);
                var compactedTokens = EstimateTokens(compactedSummary);
                if (string.IsNullOrWhiteSpace(compactedSummary) ||
                    compactedTokens + otherFixedTokens > availableTokens)
                    throw new InvalidOperationException(
                        "The conversation summary could not be reduced to fit the configured Agent context budget.");

                await snapshotWriter.SaveAsync(
                    new AgentContextSnapshotUpdate(
                        request.TenantId,
                        request.ConversationId,
                        request.OwnerUserId,
                        request.AgentRunId,
                        compactedSummary,
                        taskContext,
                        summaryWatermark),
                    cancellationToken);
                summary = compactedSummary;
                summaryTokens = compactedTokens;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                logger?.LogWarning(
                    exception,
                    "Conversation summary compaction failed for tenant {TenantId}, conversation {ConversationId}.",
                    request.TenantId,
                    request.ConversationId);
                throw new InvalidOperationException(
                    "The persisted conversation summary could not be reduced to fit the configured Agent context budget.",
                    exception);
            }
        }

        var candidatesWithLookahead = await db.AIConversationMessages.AsNoTracking()
            .Where(x => x.ConversationId == request.ConversationId &&
                        x.Sequence > summaryWatermark &&
                        x.Sequence < currentTurnStartSequence.Value &&
                        (x.Role == Aivon.ControlPlane.Entities.AIConversationMessageRole.User ||
                         x.Role == Aivon.ControlPlane.Entities.AIConversationMessageRole.Assistant))
            .OrderByDescending(x => x.Sequence)
            .Take(MaximumRecentMessages + 1)
            .Select(x => new AgentContextMessage(
                x.Role.ToString().ToLowerInvariant(), x.Content, x.Sequence))
            .ToListAsync(cancellationToken);
        var hasMoreHistory = candidatesWithLookahead.Count > MaximumRecentMessages;
        var candidates = candidatesWithLookahead
            .Take(MaximumRecentMessages)
            .ToArray();

        var remainingTokens = availableTokens - summaryTokens - otherFixedTokens;
        var selectedDescending = SelectRecentMessages(candidates, remainingTokens);
        var historyOverflow = hasMoreHistory || selectedDescending.Count < candidates.Length;
        if (historyOverflow &&
            modelCallsConsumed == 0 &&
            contextReducer is not null &&
            snapshotWriter is not null &&
            !string.IsNullOrWhiteSpace(request.ModelKey) &&
            request.MaxModelCalls > 1 &&
            request.MaxSteps > 1)
        {
            var summaryCutoff = selectedDescending.Count > 0
                ? selectedDescending[^1].Sequence
                : currentTurnStartSequence.Value;
            var reductionMessages = await db.AIConversationMessages.AsNoTracking()
                .Where(x => x.ConversationId == request.ConversationId &&
                            x.Sequence > summaryWatermark &&
                            x.Sequence < summaryCutoff)
                .OrderBy(x => x.Sequence)
                .Take(MaximumMessagesPerReduction)
                .Select(x => new AgentContextMessage(
                    x.Role.ToString().ToLowerInvariant(), x.Content, x.Sequence))
                .ToListAsync(cancellationToken);

            if (reductionMessages.Count > 0)
            {
                var maximumSummaryTokens = Math.Min(
                    Math.Clamp(request.MaxOutputTokens, 64, 1024),
                    availableTokens - otherFixedTokens - 128);
                if (maximumSummaryTokens >= 64)
                {
                    try
                    {
                        // The attempt consumes one model call and one execution step
                        // even if the provider fails or returns an unusable summary.
                        modelCallsConsumed = 1;
                        stepsConsumed = 1;
                        var reducedSummary = await contextReducer.ReduceAsync(
                            new AgentContextReductionRequest(
                                request.ModelKey,
                                summary,
                                reductionMessages,
                                maximumSummaryTokens,
                                request.MaxReductionDurationSeconds),
                            cancellationToken);

                        var reducedSummaryTokens = EstimateTokens(reducedSummary);
                        if (!string.IsNullOrWhiteSpace(reducedSummary) &&
                            reducedSummaryTokens + otherFixedTokens <= availableTokens)
                        {
                            var newWatermark = reductionMessages[^1].Sequence;
                            await snapshotWriter.SaveAsync(
                                new AgentContextSnapshotUpdate(
                                    request.TenantId,
                                    request.ConversationId,
                                    request.OwnerUserId,
                                    request.AgentRunId,
                                    reducedSummary,
                                    taskContext,
                                    newWatermark),
                                cancellationToken);

                            summary = reducedSummary;
                            summaryTokens = reducedSummaryTokens;
                            summaryWatermark = newWatermark;
                            remainingTokens = availableTokens - summaryTokens - otherFixedTokens;

                            // Exclude messages now covered by the persisted summary before
                            // rebuilding the recent window; otherwise the same history is
                            // injected twice (once in the summary and once as raw messages).
                            var unsummarizedCandidates = candidates
                                .Where(message => message.Sequence > summaryWatermark)
                                .ToArray();
                            selectedDescending = SelectRecentMessages(
                                unsummarizedCandidates, remainingTokens);
                        }
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        // Reduction is an optimization, not a prerequisite for a safe
                        // Agent run. The full transcript remains durable; use recent
                        // messages and retry summarization on a later turn.
                        logger?.LogWarning(
                            exception,
                            "Conversation context reduction failed for tenant {TenantId}, conversation {ConversationId}.",
                            request.TenantId,
                            request.ConversationId);
                    }
                }
            }
        }

        var selected = selectedDescending
            .Select(message => new AgentContextMessage(
                message.Role,
                message.Content,
                message.Sequence))
            .Reverse()
            .ToArray();
        var usedTokens = selectedDescending.Sum(message => EstimateTokens(message.Content) + 8);
        var fixedTokens = summaryTokens + otherFixedTokens;

        return new AgentContext(
            summary,
            taskContext,
            selected,
            Math.Max(summaryWatermark,
                selected.Length == 0 ? 0 : selected[^1].Sequence),
            fixedTokens + usedTokens,
            AvailableCapabilities: request.AvailableCapabilities,
            ModelCallsConsumed: modelCallsConsumed,
            StepsConsumed: stepsConsumed);
    }

    private static List<AgentContextMessage> SelectRecentMessages(
        IReadOnlyList<AgentContextMessage> candidates,
        int tokenBudget)
    {
        var selected = new List<AgentContextMessage>();
        var usedTokens = 0;
        foreach (var message in candidates)
        {
            var cost = EstimateTokens(message.Content) + 8;
            if (cost > tokenBudget - usedTokens)
                break;
            selected.Add(message);
            usedTokens += cost;
        }

        return selected;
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
