using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aivon.Agents;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

public sealed record AgentExternalEventReceipt(AgentRunSummary Run, bool Duplicate);

/// <summary>
/// Persists a user turn as a queued AgentRun. Streaming clients only read the durable
/// event log; disconnecting a reader never owns or cancels the execution.
/// </summary>
public sealed class AgentRunQueueService(
    ITenantDbContextFactory tenantDbContextFactory,
    IAgentRegistry agentRegistry,
    AgentDataProtector dataProtector,
    AgentRunStateMachine stateMachine,
    TimeProvider timeProvider)
{
    public async Task<AgentRunSummary> EnqueueAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid conversationId,
        string userMessage,
        CapabilityExecutionContext executionContext,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || conversationId == Guid.Empty)
            throw new ArgumentException("Tenant, owner and conversation identifiers are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(userMessage);
        if (userMessage.Length > 16000)
            throw new ArgumentOutOfRangeException(nameof(userMessage), "Agent messages cannot exceed 16000 characters.");
        if (executionContext.TenantId != tenantId ||
            executionContext.Actor.UserId != ownerUserId ||
            !executionContext.Actor.IsAuthenticated)
            throw new InvalidOperationException("The Agent execution context does not match the authenticated owner.");

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var conversation = await db.AIConversations.SingleOrDefaultAsync(
            x => x.Id == conversationId && x.OwnerUserId == ownerUserId,
            cancellationToken);
        if (conversation is null || conversation.Status != AIConversationStatus.Active)
            throw new KeyNotFoundException("The active Agent conversation was not found.");

        var definition = agentRegistry.Get(conversation.AgentId)
            ?? throw new InvalidOperationException($"Agent '{conversation.AgentId}' is not registered.");
        if (!definition.IsEnabled)
            throw new InvalidOperationException($"Agent '{definition.Id}' is disabled.");

        var conversationHasActiveRun = await db.AIAgentRuns.AsNoTracking().AnyAsync(x =>
            x.ConversationId == conversationId &&
            (x.Status == AIAgentRunStatus.Pending ||
             x.Status == AIAgentRunStatus.Queued ||
             x.Status == AIAgentRunStatus.Running ||
             x.Status == AIAgentRunStatus.WaitingForInput ||
             x.Status == AIAgentRunStatus.WaitingForApproval ||
             x.Status == AIAgentRunStatus.WaitingForExternalEvent ||
             x.Status == AIAgentRunStatus.Paused ||
             x.Status == AIAgentRunStatus.CancelRequested ||
             x.Status == AIAgentRunStatus.RequiresIntervention),
            cancellationToken);
        if (conversationHasActiveRun)
            throw new InvalidOperationException("The conversation already has an active AgentRun.");

        var session = await db.AIAgentSessions.AsNoTracking().SingleOrDefaultAsync(
            x => x.ConversationId == conversationId &&
                 x.AgentId == definition.Id &&
                 x.AgentVersion == definition.Version,
            cancellationToken);
        var now = timeProvider.GetUtcNow();
        var turnId = Guid.CreateVersion7();
        var run = new AIAgentRun
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentSessionId = session?.Id,
            AgentId = definition.Id,
            AgentVersion = definition.Version,
            ModelKey = definition.ModelKey,
            InitiatorUserId = ownerUserId,
            OrganizationId = executionContext.OrganizationId,
            Status = AIAgentRunStatus.Pending,
            CreatedAt = now
        };
        stateMachine.Transition(run, AIAgentRunStatus.Queued, now);

        var nextMessageSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == conversationId)
            .Select(x => (long?)x.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        db.AIAgentRuns.Add(run);
        db.AIConversationMessages.Add(new AIConversationMessage
        {
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            Sequence = nextMessageSequence + 1,
            Role = AIConversationMessageRole.User,
            Content = userMessage,
            CreatedAt = now
        });
        conversation.LastMessageAt = now;
        conversation.UpdatedAt = now;
        // Force a rowversion update even if two requests observe the same clock tick.
        db.Entry(conversation).Property(x => x.UpdatedAt).IsModified = true;
        AppendEvent(db, run, "RunQueued", new { runId = run.Id, conversationId, turnId }, now);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EventType = "AgentRun.Queued",
            PayloadJson = JsonSerializer.Serialize(new
            {
                tenantId,
                runId = run.Id,
                conversationId,
                turnId
            }),
            OccurredAt = now
        });
        try
        {
            // AIConversation uses SQL Server rowversion. Updating it in the same
            // SaveChanges transaction serializes concurrent turn admission.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new InvalidOperationException(
                "The conversation changed while the AgentRun was being queued. Retry the request.",
                exception);
        }

        return new AgentRunSummary(
            run.Id, run.ConversationId, run.TurnId, run.AgentId, run.AgentVersion,
            run.Status, run.CurrentStep, run.CreatedAt, run.StartedAt, run.CompletedAt,
            run.ErrorCode, run.ErrorMessage);
    }

    public async Task<AgentRunSummary> ResumeWithInputAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid runId,
        string userInput,
        CapabilityExecutionContext executionContext,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || runId == Guid.Empty)
            throw new ArgumentException("Tenant, owner and AgentRun identifiers are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(userInput);
        if (userInput.Length > 16000)
            throw new ArgumentOutOfRangeException(nameof(userInput), "Agent input cannot exceed 16000 characters.");
        if (executionContext.TenantId != tenantId ||
            executionContext.Actor.UserId != ownerUserId ||
            !executionContext.Actor.IsAuthenticated)
            throw new InvalidOperationException("The Agent execution context does not match the authenticated owner.");

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var run = await db.AIAgentRuns.SingleOrDefaultAsync(
            x => x.Id == runId && x.InitiatorUserId == ownerUserId,
            cancellationToken);
        if (run is null)
            throw new KeyNotFoundException("The AgentRun was not found.");
        if (run.Status != AIAgentRunStatus.WaitingForInput)
            throw new InvalidOperationException("The AgentRun is not waiting for user input.");
        if (run.OrganizationId != executionContext.OrganizationId)
            throw new UnauthorizedAccessException(
                "Switch to the organization that owns this AgentRun before submitting input.");

        var conversation = await db.AIConversations.SingleOrDefaultAsync(
            x => x.Id == run.ConversationId &&
                 x.OwnerUserId == ownerUserId &&
                 x.Status == AIConversationStatus.Active,
            cancellationToken);
        if (conversation is null)
            throw new KeyNotFoundException("The active Agent conversation was not found.");

        var definition = agentRegistry.GetVersion(run.AgentId, run.AgentVersion);
        if (definition is null || !definition.IsEnabled)
            throw new InvalidOperationException("The Agent definition is no longer available.");

        var now = timeProvider.GetUtcNow();
        var nextSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == run.ConversationId)
            .Select(x => (long?)x.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        db.AIConversationMessages.Add(new AIConversationMessage
        {
            TenantId = tenantId,
            ConversationId = run.ConversationId,
            TurnId = run.TurnId,
            Sequence = nextSequence + 1,
            Role = AIConversationMessageRole.User,
            Content = userInput,
            CreatedAt = now
        });

        stateMachine.Transition(run, AIAgentRunStatus.Queued, now);
        conversation.LastMessageAt = now;
        conversation.UpdatedAt = now;
        db.Entry(conversation).Property(x => x.UpdatedAt).IsModified = true;
        AppendEvent(db, run, "RunInputReceived", new
        {
            runId,
            turnId = run.TurnId
        }, now);
        AppendEvent(db, run, "RunResumed", new
        {
            runId,
            reason = "UserInput"
        }, now);
        AppendEvent(db, run, "RunQueued", new
        {
            runId,
            conversationId = run.ConversationId,
            turnId = run.TurnId,
            resumed = true
        }, now);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EventType = "AgentRun.Queued",
            PayloadJson = JsonSerializer.Serialize(new
            {
                tenantId,
                runId,
                conversationId = run.ConversationId,
                turnId = run.TurnId,
                resumed = true
            }),
            OccurredAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new InvalidOperationException(
                "The Agent conversation changed while input was being submitted. Retry the request.",
                exception);
        }

        return new AgentRunSummary(
            run.Id, run.ConversationId, run.TurnId, run.AgentId, run.AgentVersion,
            run.Status, run.CurrentStep, run.CreatedAt, run.StartedAt, run.CompletedAt,
            run.ErrorCode, run.ErrorMessage);
    }

    /// <summary>
    /// Atomically records an approval outcome and requeues the same AgentRun/Turn.
    /// The caller must first authorize and complete the approval operation.
    /// </summary>
    public async Task<AgentRunSummary> ResumeAfterApprovalAsync(
        Guid tenantId,
        Guid runOwnerUserId,
        Guid runId,
        Guid approvalId,
        Guid approverUserId,
        string outcomeMessage,
        string toolResultJson,
        bool approved,
        CapabilityExecutionContext executionContext,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || runOwnerUserId == Guid.Empty || runId == Guid.Empty ||
            approvalId == Guid.Empty || approverUserId == Guid.Empty)
            throw new ArgumentException("Tenant, owner, run, approval and approver identifiers are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(outcomeMessage);
        ArgumentException.ThrowIfNullOrWhiteSpace(toolResultJson);
        if (executionContext.TenantId != tenantId ||
            executionContext.Actor.UserId != approverUserId ||
            !executionContext.Actor.IsAuthenticated)
            throw new InvalidOperationException("The approval execution context does not match the authenticated approver.");

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var run = await db.AIAgentRuns.SingleOrDefaultAsync(
            x => x.Id == runId && x.InitiatorUserId == runOwnerUserId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The AgentRun was not found.");
        var expectedStatus = approved
            ? CapabilityApprovalStatus.Executed
            : CapabilityApprovalStatus.Rejected;
        var approval = await db.CapabilityApprovalRequests.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == approvalId && x.TenantId == tenantId &&
                 x.AgentRunId == runId && x.InitiatorId == runOwnerUserId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The approval request does not belong to this AgentRun.");
        if (approval.Status != expectedStatus || approval.ApproverId != approverUserId)
            throw new InvalidOperationException("The approval outcome has not been durably completed by this approver.");
        if (run.OrganizationId != executionContext.OrganizationId)
            throw new UnauthorizedAccessException("Switch to the organization that owns this AgentRun.");
        if (run.Status == AIAgentRunStatus.Queued)
        {
            var alreadyResolved = await db.AIAgentToolCalls.AsNoTracking().AnyAsync(
                x => x.AgentRunId == runId && x.OperationId == approval.OperationId &&
                     x.Status == (approved ? AIAgentToolCallStatus.Succeeded : AIAgentToolCallStatus.Failed),
                cancellationToken);
            if (alreadyResolved)
                return new AgentRunSummary(
                    run.Id, run.ConversationId, run.TurnId, run.AgentId, run.AgentVersion,
                    run.Status, run.CurrentStep, run.CreatedAt, run.StartedAt, run.CompletedAt,
                    run.ErrorCode, run.ErrorMessage);
        }
        if (run.Status != AIAgentRunStatus.WaitingForApproval)
            throw new InvalidOperationException("The AgentRun is not waiting for approval.");


        var toolCall = await db.AIAgentToolCalls.SingleOrDefaultAsync(
            x => x.AgentRunId == runId && x.OperationId == approval.OperationId &&
                 x.Status == AIAgentToolCallStatus.PendingApproval,
            cancellationToken)
            ?? throw new InvalidOperationException("The pending Agent tool call for this approval was not found.");

        var conversation = await db.AIConversations.SingleOrDefaultAsync(
            x => x.Id == run.ConversationId && x.OwnerUserId == runOwnerUserId &&
                 x.Status == AIConversationStatus.Active,
            cancellationToken)
            ?? throw new KeyNotFoundException("The active Agent conversation was not found.");

        var now = timeProvider.GetUtcNow();
        var nextSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == run.ConversationId)
            .Select(x => (long?)x.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        db.AIConversationMessages.Add(new AIConversationMessage
        {
            TenantId = tenantId,
            ConversationId = run.ConversationId,
            TurnId = run.TurnId,
            Sequence = nextSequence + 1,
            Role = AIConversationMessageRole.User,
            Content = outcomeMessage,
            ContentType = AIConversationContentType.ApprovalNotice,
            MetadataJson = JsonSerializer.Serialize(new { approvalId, approved, operationId = approval.OperationId }),
            CreatedAt = now
        });

        toolCall.Status = approved ? AIAgentToolCallStatus.Succeeded : AIAgentToolCallStatus.Failed;
        toolCall.ResultJson = dataProtector.Protect(
            tenantId, "tool-result", Guid.ParseExact(toolCall.ToolCallId, "N"), toolResultJson);
        toolCall.ErrorCode = approved ? null : "capability.approval.rejected";
        toolCall.ErrorMessage = approved ? null : "The requested capability operation was rejected.";
        toolCall.CompletedAt = now;

        stateMachine.Transition(run, AIAgentRunStatus.Queued, now);
        conversation.LastMessageAt = now;
        conversation.UpdatedAt = now;
        db.Entry(conversation).Property(x => x.UpdatedAt).IsModified = true;
        AppendEvent(db, run, "RunApprovalResolved", new
        {
            runId, approvalId, approved, operationId = approval.OperationId
        }, now);
        AppendEvent(db, run, "RunResumed", new
        {
            runId, reason = "Approval", approvalId, approved
        }, now);
        AppendEvent(db, run, "RunQueued", new
        {
            runId, conversationId = run.ConversationId, turnId = run.TurnId, resumed = true
        }, now);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EventType = "AgentRun.Queued",
            PayloadJson = JsonSerializer.Serialize(new
            {
                tenantId, runId, conversationId = run.ConversationId, turnId = run.TurnId,
                resumed = true, approvalId
            }),
            OccurredAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new InvalidOperationException(
                "The AgentRun changed while its approval outcome was being recorded. Refresh and retry.",
                exception);
        }

        return new AgentRunSummary(
            run.Id, run.ConversationId, run.TurnId, run.AgentId, run.AgentVersion,
            run.Status, run.CurrentStep, run.CreatedAt, run.StartedAt, run.CompletedAt,
            run.ErrorCode, run.ErrorMessage);
    }

    /// <summary>
    /// Persists an external event and resumes the exact waiting AgentRun in one tenant transaction.
    /// Event source + caller-supplied key form a tenant-scoped inbox identity.
    /// Integration adapters must authenticate the provider before calling this method; it does not
    /// validate webhook signatures or provider credentials itself.
    /// </summary>
    public async Task<AgentExternalEventReceipt> ResumeWithExternalEventAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid runId,
        string eventSource,
        string deduplicationKey,
        string payloadJson,
        CapabilityExecutionContext executionContext,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || runId == Guid.Empty)
            throw new ArgumentException("Tenant, owner and AgentRun identifiers are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(eventSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(deduplicationKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        if (eventSource.Length > 120 || deduplicationKey.Length > 200 || payloadJson.Length > 16000)
            throw new ArgumentOutOfRangeException(nameof(payloadJson), "External event source, key or payload exceeds its limit.");
        if (executionContext.TenantId != tenantId ||
            executionContext.Actor.UserId != ownerUserId ||
            !executionContext.Actor.IsAuthenticated)
            throw new InvalidOperationException("The external event context does not match the authenticated AgentRun owner.");
        try
        {
            using var _ = JsonDocument.Parse(payloadJson);
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("External event payload must be valid JSON.", nameof(payloadJson), exception);
        }

        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson)));
        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var existing = await db.AIAgentRunEvents.AsNoTracking().SingleOrDefaultAsync(
            x => x.EventSource == eventSource &&
                 x.DeduplicationKey == deduplicationKey,
            cancellationToken);
        if (existing is not null)
        {
            if (existing.AgentRunId != runId)
                throw new InvalidOperationException("The external event key has already been consumed by another AgentRun.");
            if (!string.Equals(existing.PayloadHash, payloadHash, StringComparison.Ordinal))
                throw new InvalidOperationException("The external event key was already used with a different payload.");
            var existingRun = await db.AIAgentRuns.AsNoTracking().SingleAsync(
                x => x.Id == runId && x.InitiatorUserId == ownerUserId, cancellationToken);
            if (existingRun.OrganizationId != executionContext.OrganizationId)
                throw new UnauthorizedAccessException("Switch to the organization that owns this AgentRun.");
            return new AgentExternalEventReceipt(ToSummary(existingRun), true);
        }

        var run = await db.AIAgentRuns.SingleOrDefaultAsync(
            x => x.Id == runId && x.InitiatorUserId == ownerUserId,
            cancellationToken)
            ?? throw new KeyNotFoundException("The AgentRun was not found.");
        if (run.Status != AIAgentRunStatus.WaitingForExternalEvent)
            throw new InvalidOperationException("The AgentRun is not waiting for an external event.");
        if (run.OrganizationId != executionContext.OrganizationId)
            throw new UnauthorizedAccessException("Switch to the organization that owns this AgentRun.");

        var conversation = await db.AIConversations.SingleOrDefaultAsync(
            x => x.Id == run.ConversationId &&
                 x.OwnerUserId == ownerUserId &&
                 x.Status == AIConversationStatus.Active,
            cancellationToken)
            ?? throw new KeyNotFoundException("The active Agent conversation was not found.");

        var now = timeProvider.GetUtcNow();
        var nextSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == run.ConversationId)
            .Select(x => (long?)x.Sequence)
            .MaxAsync(cancellationToken) ?? 0;
        var eventId = Guid.CreateVersion7();
        db.AIConversationMessages.Add(new AIConversationMessage
        {
            TenantId = tenantId,
            ConversationId = run.ConversationId,
            TurnId = run.TurnId,
            Sequence = nextSequence + 1,
            Role = AIConversationMessageRole.System,
            ContentType = AIConversationContentType.SystemNotice,
            Content = $"External event received from '{eventSource}'. Its protected payload is attached to this platform notice.",
            MetadataJson = JsonSerializer.Serialize(new { eventSource, deduplicationKey, externalEventId = eventId }),
            CreatedAt = now
        });

        stateMachine.Transition(run, AIAgentRunStatus.Queued, now);
        conversation.LastMessageAt = now;
        conversation.UpdatedAt = now;
        db.Entry(conversation).Property(x => x.UpdatedAt).IsModified = true;

        var sequence = ++run.LastEventSequence;
        db.AIAgentRunEvents.Add(new AIAgentRunEvent
        {
            Id = eventId,
            TenantId = tenantId,
            AgentRunId = run.Id,
            Sequence = sequence,
            EventType = "ExternalEventReceived",
            EventSource = eventSource,
            DeduplicationKey = deduplicationKey,
            PayloadHash = payloadHash,
            PayloadJson = dataProtector.Protect(tenantId, "run-event", eventId,
                JsonSerializer.Serialize(new
                {
                    text = $"External event received from '{eventSource}'.",
                    eventSource,
                    payloadJson
                })),
            CreatedAt = now
        });
        AppendEvent(db, run, "RunResumed", new { runId, reason = "ExternalEvent", eventSource }, now);
        AppendEvent(db, run, "RunQueued", new
        {
            runId, conversationId = run.ConversationId, turnId = run.TurnId, resumed = true
        }, now);
        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EventType = "AgentRun.Queued",
            PayloadJson = JsonSerializer.Serialize(new
            {
                tenantId, runId, conversationId = run.ConversationId, turnId = run.TurnId,
                resumed = true, eventSource
            }),
            OccurredAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A concurrent delivery may have committed the same inbox key first.
            // Use a fresh context because the failed context still tracks its pending inserts.
            var retryDb = await tenantDbContextFactory.CreateAsync(tenantId, CancellationToken.None);
            var raced = await retryDb.AIAgentRunEvents.AsNoTracking().SingleOrDefaultAsync(
                x => x.EventSource == eventSource &&
                     x.DeduplicationKey == deduplicationKey,
                CancellationToken.None);
            if (raced is null)
                throw;
            if (raced.AgentRunId != runId)
                throw new InvalidOperationException("The external event key has already been consumed by another AgentRun.");
            if (!string.Equals(raced.PayloadHash, payloadHash, StringComparison.Ordinal))
                throw new InvalidOperationException("The external event key was already used with a different payload.");
            var racedRun = await retryDb.AIAgentRuns.AsNoTracking().SingleAsync(
                x => x.Id == runId && x.InitiatorUserId == ownerUserId,
                CancellationToken.None);
            return new AgentExternalEventReceipt(ToSummary(racedRun), true);
        }

        return new AgentExternalEventReceipt(ToSummary(run), false);
    }

    private static AgentRunSummary ToSummary(AIAgentRun run) =>
        new(run.Id, run.ConversationId, run.TurnId, run.AgentId, run.AgentVersion,
            run.Status, run.CurrentStep, run.CreatedAt, run.StartedAt, run.CompletedAt,
            run.ErrorCode, run.ErrorMessage);

    public async IAsyncEnumerable<AgentRuntimeEvent> StreamEventsAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid runId,
        long afterSequence = 0,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || runId == Guid.Empty)
            yield break;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var owned = await db.AIAgentRuns.AsNoTracking().AnyAsync(
            x => x.Id == runId && x.InitiatorUserId == ownerUserId,
            cancellationToken);
        if (!owned)
            yield break;

        var sequence = Math.Max(0, afterSequence);
        while (!cancellationToken.IsCancellationRequested)
        {
            var events = await db.AIAgentRunEvents.AsNoTracking()
                .Where(x => x.AgentRunId == runId && x.Sequence > sequence)
                .OrderBy(x => x.Sequence)
                .Take(200)
                .ToListAsync(cancellationToken);

            foreach (var item in events)
            {
                sequence = item.Sequence;
                var payloadJson = dataProtector.Unprotect(
                    tenantId, "run-event", item.Id, item.PayloadJson);
                using var payload = JsonDocument.Parse(payloadJson);
                var root = payload.RootElement;
                var runtimeEvent = ToRuntimeEvent(item.EventType, root, runId);
                if (runtimeEvent is not null)
                    yield return runtimeEvent with { Sequence = item.Sequence };
            }

            var status = await db.AIAgentRuns.AsNoTracking()
                .Where(x => x.Id == runId && x.InitiatorUserId == ownerUserId)
                .Select(x => (AIAgentRunStatus?)x.Status)
                .SingleOrDefaultAsync(cancellationToken);
            if (status is null || (IsExecutionSettled(status.Value) && events.Count == 0))
                yield break;

            await Task.Delay(TimeSpan.FromMilliseconds(300), timeProvider, cancellationToken);
        }
    }

    private static bool IsExecutionSettled(AIAgentRunStatus status) =>
        AgentRunStateMachine.IsTerminal(status) ||
        status is AIAgentRunStatus.RequiresIntervention or
            AIAgentRunStatus.WaitingForInput or
            AIAgentRunStatus.WaitingForApproval or
            AIAgentRunStatus.WaitingForExternalEvent or
            AIAgentRunStatus.Paused;

    private void AppendEvent(
        TenantDbContext db,
        AIAgentRun run,
        string eventType,
        object payload,
        DateTimeOffset occurredAt)
    {
        run.LastEventSequence++;
        var eventId = Guid.CreateVersion7();
        db.AIAgentRunEvents.Add(new AIAgentRunEvent
        {
            Id = eventId,
            TenantId = run.TenantId,
            AgentRunId = run.Id,
            Sequence = run.LastEventSequence,
            EventType = eventType,
            PayloadJson = dataProtector.Protect(
                run.TenantId, "run-event", eventId, JsonSerializer.Serialize(payload)),
            CreatedAt = occurredAt
        });
    }

    private static AgentRuntimeEvent? ToRuntimeEvent(
        string eventType,
        JsonElement payload,
        Guid runId)
    {
        string? text = payload.TryGetProperty("text", out var textValue) &&
                       textValue.ValueKind == JsonValueKind.String
            ? textValue.GetString()
            : null;
        string? errorCode = payload.TryGetProperty("errorCode", out var errorValue) &&
                            errorValue.ValueKind == JsonValueKind.String
            ? errorValue.GetString()
            : null;
        string? errorMessage = payload.TryGetProperty("errorMessage", out var messageValue) &&
                               messageValue.ValueKind == JsonValueKind.String
            ? messageValue.GetString()
            : null;
        var type = eventType switch
        {
            "RunQueued" => AgentRuntimeEventType.RunQueued,
            "RunStarted" => AgentRuntimeEventType.RunStarted,
            "RunInputReceived" => AgentRuntimeEventType.RunInputReceived,
            "RunResumed" => AgentRuntimeEventType.RunResumed,
            "TextDelta" => AgentRuntimeEventType.TextDelta,
            "ToolStarted" => AgentRuntimeEventType.ToolStarted,
            "ToolCompleted" => AgentRuntimeEventType.ToolCompleted,
            "ToolApprovalRequested" => AgentRuntimeEventType.ToolApprovalRequested,
            "RunApprovalResolved" => AgentRuntimeEventType.RunApprovalResolved,
            "ExternalEventReceived" => AgentRuntimeEventType.ExternalEventReceived,
            "RunRetryScheduled" => AgentRuntimeEventType.RunRetryScheduled,
            "MessageCompleted" => AgentRuntimeEventType.MessageCompleted,
            "RunCompleted" => AgentRuntimeEventType.RunCompleted,
            "RunFailed" or "RunExpired" => AgentRuntimeEventType.RunFailed,
            "RunCancelled" => AgentRuntimeEventType.RunCancelled,
            "RunRequiresIntervention" => AgentRuntimeEventType.RunRequiresIntervention,
            "RunWaitingForInput" => AgentRuntimeEventType.RunWaitingForInput,
            "RunWaitingForApproval" => AgentRuntimeEventType.RunWaitingForApproval,
            "RunWaitingForExternalEvent" => AgentRuntimeEventType.RunWaitingForExternalEvent,
            "RunPaused" => AgentRuntimeEventType.RunPaused,
            _ => (AgentRuntimeEventType?)null
        };
        return type is null
            ? null
            : new AgentRuntimeEvent(
                type.Value, Text: text, ErrorCode: errorCode, ErrorMessage: errorMessage, RunId: runId);
    }
}
