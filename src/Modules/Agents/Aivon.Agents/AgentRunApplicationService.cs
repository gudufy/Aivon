using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Aivon.Agents;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aivon.Agents.Runtime;

public sealed record AgentRunSummary(
    Guid Id,
    Guid ConversationId,
    Guid TurnId,
    string AgentId,
    string AgentVersion,
    AIAgentRunStatus Status,
    string? CurrentStep,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorCode,
    string? ErrorMessage);

public sealed record AgentRunEventRecord(
    long Sequence,
    string EventType,
    string PayloadJson,
    DateTimeOffset CreatedAt);

public sealed class AgentRunApplicationService(
    ITenantDbContextFactory tenantDbContextFactory,
    IAgentRegistry agentRegistry,
    IAgentRuntime agentRuntime,
    AgentDataProtector dataProtector,
    AgentRunCancellationRegistry cancellationRegistry,
    AgentRunStateMachine stateMachine,
    TimeProvider timeProvider)
{
    public async Task<bool> CancelAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || runId == Guid.Empty)
            return false;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var run = await db.AIAgentRuns.SingleOrDefaultAsync(
            x => x.Id == runId && x.InitiatorUserId == ownerUserId,
            cancellationToken);
        if (run is null || AgentRunStateMachine.IsTerminal(run.Status))
            return false;

        var now = timeProvider.GetUtcNow();
        run.CancellationRequestedAt ??= now;
        if (run.Status == AIAgentRunStatus.Running)
            stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, now);
        else if (run.Status != AIAgentRunStatus.CancelRequested)
        {
            stateMachine.Transition(run, AIAgentRunStatus.Cancelled, now, "agent.run.cancelled");
            AddRunEvent(db, run, "RunCancelled", new { runId }, now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await db.Entry(run).ReloadAsync(cancellationToken);
            if (AgentRunStateMachine.IsTerminal(run.Status))
                return run.Status == AIAgentRunStatus.Cancelled;
            if (run.Status == AIAgentRunStatus.Running)
            {
                stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, now);
                await db.SaveChangesAsync(cancellationToken);
            }
            else if (run.Status != AIAgentRunStatus.CancelRequested)
            {
                stateMachine.Transition(run, AIAgentRunStatus.Cancelled, now, "agent.run.cancelled");
                AddRunEvent(db, run, "RunCancelled", new { runId }, now);
                await db.SaveChangesAsync(cancellationToken);
                return true;
            }
        }

        if (run.Status == AIAgentRunStatus.Cancelled)
            return true;
        if (cancellationRegistry.Cancel(runId))
            return true;

        // A hosted worker is cancelled through the persisted CancelRequested state.
        // Keep that state while its lease is active so it can stop cooperatively and
        // finalize its own run instead of racing an immediate API-side terminal update.
        var activeWorkerLease = await db.AIAgentRunLocks.AsNoTracking().AnyAsync(x =>
            x.AgentRunId == runId &&
            x.LeaseOwner != null &&
            x.LeaseExpiresAt > timeProvider.GetUtcNow(),
            cancellationToken);
        if (run.Status == AIAgentRunStatus.CancelRequested && activeWorkerLease)
            return true;

        await db.Entry(run).ReloadAsync(cancellationToken);
        if (AgentRunStateMachine.IsTerminal(run.Status))
            return run.Status == AIAgentRunStatus.Cancelled;
        if (run.Status == AIAgentRunStatus.Running)
            stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, now);
        stateMachine.Transition(run, AIAgentRunStatus.Cancelled, now, "agent.run.cancelled");
        AddRunEvent(db, run, "RunCancelled", new { runId }, now);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<AgentRunSummary?> GetRunAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || runId == Guid.Empty)
            return null;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var run = await db.AIAgentRuns.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == runId && x.InitiatorUserId == ownerUserId,
            cancellationToken);
        return run is null ? null : ToSummary(run);
    }

    public async Task<IReadOnlyList<AgentRunEventRecord>?> GetEventsAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid runId,
        long afterSequence = 0,
        int pageSize = 100,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty || ownerUserId == Guid.Empty || runId == Guid.Empty)
            return null;

        var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var owned = await db.AIAgentRuns.AsNoTracking().AnyAsync(
            x => x.Id == runId && x.InitiatorUserId == ownerUserId,
            cancellationToken);
        if (!owned)
            return null;

        var events = await db.AIAgentRunEvents.AsNoTracking()
            .Where(x => x.AgentRunId == runId && x.Sequence > afterSequence)
            .OrderBy(x => x.Sequence)
            .Take(Math.Clamp(pageSize, 1, 500))
            .ToListAsync(cancellationToken);
        return events.Select(x => new AgentRunEventRecord(
            x.Sequence,
            x.EventType,
            dataProtector.Unprotect(tenantId, "run-event", x.Id, x.PayloadJson),
            x.CreatedAt)).ToArray();
    }

    public async IAsyncEnumerable<AgentRuntimeEvent> RunStreamingAsync(
        Guid tenantId,
        Guid ownerUserId,
        Guid conversationId,
        string userMessage,
        CapabilityExecutionContext executionContext,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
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

        var session = await db.AIAgentSessions.SingleOrDefaultAsync(
            x => x.ConversationId == conversationId &&
                 x.AgentId == definition.Id &&
                 x.AgentVersion == definition.Version,
            cancellationToken);
        var sessionId = session?.Id ?? Guid.CreateVersion7();
        var sessionState = session is null
            ? null
            : dataProtector.Unprotect(
                tenantId, "session-state", session.Id, session.SessionStateJson);

        var turnId = Guid.CreateVersion7();
        var runId = Guid.CreateVersion7();
        var now = timeProvider.GetUtcNow();
        var nextMessageSequence = await db.AIConversationMessages
            .Where(x => x.ConversationId == conversationId)
            .Select(x => (long?)x.Sequence)
            .MaxAsync(cancellationToken) ?? 0;

        var run = new AIAgentRun
        {
            Id = runId,
            TenantId = tenantId,
            ConversationId = conversationId,
            TurnId = turnId,
            AgentSessionId = sessionId,
            AgentId = definition.Id,
            AgentVersion = definition.Version,
            ModelKey = definition.ModelKey,
            InitiatorUserId = ownerUserId,
            OrganizationId = executionContext.OrganizationId,
            Status = AIAgentRunStatus.Pending,
            CreatedAt = now,
            StartedAt = now
        };
        stateMachine.Transition(run, AIAgentRunStatus.Queued, now);
        stateMachine.Transition(run, AIAgentRunStatus.Running, now);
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
        AddRunEvent(db, run, "RunStarted", new { runId, conversationId, turnId }, now);
        await db.SaveChangesAsync(cancellationToken);

        using var cancellationRegistration = cancellationRegistry.Register(runId);
        var finalized = false;
        try
        {
            yield return new AgentRuntimeEvent(AgentRuntimeEventType.RunStarted, RunId: runId, ConversationId: conversationId, Sequence: 1);

        var request = new AgentRunRequest(
            tenantId,
            conversationId,
            runId,
            turnId,
            definition.Id,
            definition.Version,
            userMessage,
            sessionState,
            executionContext with
            {
                ConversationId = conversationId,
                AgentRunId = runId
            });

        var responseText = new StringBuilder();
        string? newSessionState = null;
        var completed = false;
        var timedOut = false;
        var cancelled = false;
        string? failureMessage = null;
        string? failureCode = null;

        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(Math.Clamp(definition.ExecutionPolicy.MaxDurationSeconds, 1, 3600)));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, cancellationRegistration.Token, timeout.Token);

        await using (var enumerator = agentRuntime.RunStreamingAsync(request, linked.Token)
                         .GetAsyncEnumerator(linked.Token))
        {
            while (true)
            {
                bool hasNext;
                try
                {
                    hasNext = await enumerator.MoveNextAsync();
                }
                catch (OperationCanceledException) when (
                    timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    timedOut = true;
                    break;
                }
                catch (OperationCanceledException) when (
                    cancellationToken.IsCancellationRequested ||
                    cancellationRegistration.Token.IsCancellationRequested)
                {
                    cancelled = true;
                    failureMessage = "The Agent run was cancelled.";
                    break;
                }
                catch (AgentExecutionBudgetExceededException exception)
                {
                    failureCode = exception.ErrorCode;
                    failureMessage = "The Agent execution budget was exhausted.";
                    break;
                }
                catch (Exception)
                {
                    failureMessage = "The Agent run failed. Check the run events for diagnostic details.";
                    break;
                }

                if (!hasNext)
                    break;

                var runtimeEvent = enumerator.Current;
                if (runtimeEvent.Type == AgentRuntimeEventType.TextDelta &&
                    !string.IsNullOrEmpty(runtimeEvent.Text))
                    responseText.Append(runtimeEvent.Text);

                if (runtimeEvent.Type == AgentRuntimeEventType.MessageCompleted &&
                    runtimeEvent.Text is not null)
                {
                    responseText.Clear();
                    responseText.Append(runtimeEvent.Text);
                }

                if (runtimeEvent.Type == AgentRuntimeEventType.RunCompleted)
                {
                    newSessionState = runtimeEvent.SessionStateJson;
                    completed = !string.IsNullOrWhiteSpace(newSessionState);
                    continue;
                }

                if (runtimeEvent.Type == AgentRuntimeEventType.RunFailed)
                {
                    failureMessage = runtimeEvent.ErrorMessage;
                    continue;
                }

                if (runtimeEvent.Type != AgentRuntimeEventType.RunStarted)
                    yield return runtimeEvent with { RunId = runId, ConversationId = conversationId };
            }
        }

        if (!completed && failureMessage is null && !timedOut && !cancelled)
            failureMessage = "Agent runtime ended without a persisted session state.";

        await db.Entry(run).ReloadAsync(CancellationToken.None);
        if (run.Status == AIAgentRunStatus.CancelRequested ||
            run.CancellationRequestedAt is not null)
        {
            cancelled = true;
            timedOut = false;
            completed = false;
        }

        var finishedAt = timeProvider.GetUtcNow();
        if (completed && newSessionState is not null)
        {
            if (session is null)
            {
                session = new AIAgentSession
                {
                    Id = sessionId,
                    TenantId = tenantId,
                    ConversationId = conversationId,
                    AgentId = definition.Id,
                    AgentVersion = definition.Version,
                    ModelKey = definition.ModelKey,
                    SessionStateJson = dataProtector.Protect(
                        tenantId, "session-state", sessionId, newSessionState),
                    LastAgentRunId = runId,
                    CreatedAt = now,
                    UpdatedAt = finishedAt
                };
                db.AIAgentSessions.Add(session);
            }
            else
            {
                session.SessionStateJson = dataProtector.Protect(
                    tenantId, "session-state", sessionId, newSessionState);
                session.LastAgentRunId = runId;
                session.UpdatedAt = finishedAt;
            }

            stateMachine.Transition(run, AIAgentRunStatus.Succeeded, finishedAt);
            if (responseText.Length > 0)
            {
                db.AIConversationMessages.Add(new AIConversationMessage
                {
                    TenantId = tenantId,
                    ConversationId = conversationId,
                    TurnId = turnId,
                    Sequence = nextMessageSequence + 2,
                    Role = AIConversationMessageRole.Assistant,
                    Content = responseText.ToString(),
                    CreatedAt = finishedAt
                });
                conversation.LastMessageAt = finishedAt;
            }
            AddRunEvent(db, run, "RunCompleted", new { runId }, finishedAt);
        }
        else
        {
            var targetStatus = timedOut
                ? AIAgentRunStatus.Expired
                : cancelled ? AIAgentRunStatus.Cancelled : AIAgentRunStatus.Failed;
            var errorCode = timedOut ? "agent.run.timeout" :
                cancelled ? "agent.run.cancelled" : failureCode ?? "agent.run.failed";
            if (targetStatus == AIAgentRunStatus.Cancelled &&
                run.Status == AIAgentRunStatus.Running)
                stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, finishedAt);
            stateMachine.Transition(run, targetStatus, finishedAt, errorCode, failureMessage);
            AddRunEvent(db, run, timedOut ? "RunExpired" : cancelled ? "RunCancelled" : "RunFailed",
                new { runId, errorCode = run.ErrorCode }, finishedAt);
        }

        conversation.UpdatedAt = finishedAt;
        await db.SaveChangesAsync(CancellationToken.None);
        finalized = true;

        if (completed)
            yield return new AgentRuntimeEvent(
                AgentRuntimeEventType.RunCompleted,
                Text: responseText.ToString(),
                SessionStateJson: null,
                RunId: runId,
                ConversationId: conversationId,
                Sequence: run.LastEventSequence);
        else
            yield return new AgentRuntimeEvent(
                AgentRuntimeEventType.RunFailed,
                ErrorCode: run.ErrorCode,
                ErrorMessage: failureMessage ?? run.ErrorMessage,
                RunId: runId,
                ConversationId: conversationId,
                Sequence: run.LastEventSequence);
        }
        finally
        {
            if (!finalized)
            {
                cancellationRegistry.Cancel(runId);
                if (!AgentRunStateMachine.IsTerminal(run.Status))
                {
                    var abandonedAt = timeProvider.GetUtcNow();
                    if (run.Status == AIAgentRunStatus.Running)
                        stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, abandonedAt);
                    stateMachine.Transition(
                        run, AIAgentRunStatus.Cancelled, abandonedAt,
                        "agent.run.abandoned",
                        "The streaming client disconnected before the run completed.");
                    AddRunEvent(db, run, "RunCancelled", new { runId, reason = "client-disconnected" }, abandonedAt);
                    try
                    {
                        await db.SaveChangesAsync(CancellationToken.None);
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        foreach (var pendingEvent in db.ChangeTracker.Entries<AIAgentRunEvent>()
                                     .Where(x => x.Entity.AgentRunId == runId && x.State == EntityState.Added)
                                     .ToArray())
                            pendingEvent.State = EntityState.Detached;
                        await db.Entry(run).ReloadAsync(CancellationToken.None);
                        if (!AgentRunStateMachine.IsTerminal(run.Status))
                        {
                            if (run.Status == AIAgentRunStatus.Running)
                                stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, abandonedAt);
                            stateMachine.Transition(
                                run, AIAgentRunStatus.Cancelled, abandonedAt,
                                "agent.run.abandoned",
                                "The streaming client disconnected before the run completed.");
                            AddRunEvent(db, run, "RunCancelled", new { runId, reason = "client-disconnected" }, abandonedAt);
                            await db.SaveChangesAsync(CancellationToken.None);
                        }
                    }
                }
            }
        }
    }

    private static AgentRunSummary ToSummary(AIAgentRun run) =>

        new(
            run.Id, run.ConversationId, run.TurnId, run.AgentId, run.AgentVersion,
            run.Status, run.CurrentStep, run.CreatedAt, run.StartedAt, run.CompletedAt,
            run.ErrorCode, run.ErrorMessage);

    private void AddRunEvent(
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
}
