using System.Text.Json;
using Aivon.Agents;
using Aivon.Agents.Runtime;
using Aivon.Capabilities;
using Aivon.ControlPlane.Entities;
using Aivon.ControlPlane.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentRunQueueServiceTests
{
    [Fact]
    public async Task Enqueue_persists_user_turn_and_queued_run_without_starting_execution()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var protector = CreateProtector();
        var service = CreateService(factory, protector);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

        var queued = await service.EnqueueAsync(
            tenantId, userId, conversationId, "Hello agent", context);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == queued.Id);
        var message = await db.AIConversationMessages.SingleAsync(x => x.TurnId == queued.TurnId);
        var runEvent = await db.AIAgentRunEvents.SingleAsync(x => x.AgentRunId == queued.Id);
        var outboxEvent = await db.OutboxMessages.SingleAsync(
            x => x.EventType == "AgentRun.Queued");

        Assert.Equal(AIAgentRunStatus.Queued, queued.Status);
        Assert.Equal(AIAgentRunStatus.Queued, run.Status);
        Assert.Null(run.StartedAt);
        Assert.Equal(AIConversationMessageRole.User, message.Role);
        Assert.Equal("Hello agent", message.Content);
        Assert.Equal("RunQueued", runEvent.EventType);
        Assert.Contains(queued.Id.ToString(), outboxEvent.PayloadJson);
        Assert.Contains(queued.Id.ToString(),
            protector.Unprotect(tenantId, "run-event", runEvent.Id, runEvent.PayloadJson));
    }

    [Fact]
    public async Task Enqueue_rejects_a_second_active_run_for_the_same_conversation()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var service = CreateService(factory, CreateProtector());
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());

        await service.EnqueueAsync(tenantId, userId, conversationId, "First turn", context);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.EnqueueAsync(tenantId, userId, conversationId, "Second turn", context));
    }

    [Fact]
    public async Task Resume_with_input_requeues_the_same_run_and_persists_input_and_outbox()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var protector = CreateProtector();
        var service = CreateService(factory, protector);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var original = await service.EnqueueAsync(
            tenantId, userId, conversationId, "Initial request", context);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == original.Id);
        var now = DateTimeOffset.UtcNow;
        var stateMachine = new AgentRunStateMachine();
        stateMachine.Transition(run, AIAgentRunStatus.Running, now);
        stateMachine.Transition(run, AIAgentRunStatus.WaitingForInput, now);
        await db.SaveChangesAsync();

        var resumed = await service.ResumeWithInputAsync(
            tenantId, userId, original.Id, "Here is the missing information", context);

        var verify = await factory.CreateAsync(tenantId, CancellationToken.None);
        var persistedRun = await verify.AIAgentRuns.SingleAsync(x => x.Id == original.Id);
        var messages = await verify.AIConversationMessages
            .Where(x => x.ConversationId == conversationId)
            .OrderBy(x => x.Sequence)
            .ToListAsync();
        var events = await verify.AIAgentRunEvents
            .Where(x => x.AgentRunId == original.Id)
            .OrderBy(x => x.Sequence)
            .ToListAsync();
        var outbox = await verify.OutboxMessages
            .Where(x => x.EventType == "AgentRun.Queued")
            .ToListAsync();

        Assert.Equal(original.Id, resumed.Id);
        Assert.Equal(original.TurnId, resumed.TurnId);
        Assert.Equal(AIAgentRunStatus.Queued, persistedRun.Status);
        Assert.Equal(2, messages.Count);
        Assert.Equal("Here is the missing information", messages[1].Content);
        Assert.Equal(original.TurnId, messages[1].TurnId);
        Assert.Equal(["RunQueued", "RunInputReceived", "RunResumed", "RunQueued"],
            events.Select(x => x.EventType));
        var streamed = new List<AgentRuntimeEvent>();
        await foreach (var item in service.StreamEventsAsync(tenantId, userId, original.Id))
        {
            streamed.Add(item);
            if (streamed.Count == 4)
                break;
        }
        Assert.Equal(
            [
                AgentRuntimeEventType.RunQueued,
                AgentRuntimeEventType.RunInputReceived,
                AgentRuntimeEventType.RunResumed,
                AgentRuntimeEventType.RunQueued
            ],
            streamed.Select(x => x.Type));
        Assert.Equal(2, outbox.Count);
    }

    [Theory]
    [InlineData(true, CapabilityApprovalStatus.Executed, AIAgentToolCallStatus.Succeeded)]
    [InlineData(false, CapabilityApprovalStatus.Rejected, AIAgentToolCallStatus.Failed)]
    public async Task Approval_outcome_updates_tool_call_and_requeues_the_same_run_atomically(
        bool approved,
        CapabilityApprovalStatus approvalStatus,
        AIAgentToolCallStatus expectedToolStatus)
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var ownerId = Guid.CreateVersion7();
        var approverId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        var approvalId = Guid.CreateVersion7();
        var operationId = Guid.CreateVersion7();
        var toolCallId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, ownerId, conversationId);
        var protector = CreateProtector();
        var service = CreateService(factory, protector);
        var ownerContext = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(ownerId, null, "Owner", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var queued = await service.EnqueueAsync(
            tenantId, ownerId, conversationId, "Initial request", ownerContext);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == queued.Id);
        var now = DateTimeOffset.UtcNow;
        var stateMachine = new AgentRunStateMachine();
        stateMachine.Transition(run, AIAgentRunStatus.Running, now);
        stateMachine.Transition(run, AIAgentRunStatus.WaitingForApproval, now);
        db.CapabilityApprovalRequests.Add(new CapabilityApprovalRequest
        {
            Id = approvalId,
            TenantId = tenantId,
            CapabilityId = "crm.order.create",
            ContractVersion = 1,
            InitiatorId = ownerId,
            ApproverId = approverId,
            AgentRunId = run.Id,
            ConversationId = conversationId,
            OperationId = operationId,
            ParametersSnapshot = "{}",
            ParametersHash = "hash",
            IdempotencyKey = toolCallId.ToString("N"),
            ApprovalPermission = "capability.approval.approve",
            Status = approvalStatus,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(10)
        });
        db.AIAgentToolCalls.Add(new AIAgentToolCall
        {
            TenantId = tenantId,
            AgentRunId = run.Id,
            ToolCallId = toolCallId.ToString("N"),
            CapabilityId = "crm.order.create",
            Status = AIAgentToolCallStatus.PendingApproval,
            InputJson = protector.Protect(tenantId, "tool-input", toolCallId, "{}"),
            OperationId = operationId,
            StartedAt = now
        });
        await db.SaveChangesAsync();

        var approverContext = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(approverId, null, "Approver", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var toolResult = JsonSerializer.Serialize(new { status = approved ? "Succeeded" : "Rejected" });
        var resumed = await service.ResumeAfterApprovalAsync(
            tenantId, ownerId, run.Id, approvalId, approverId,
            approved ? "Approved and executed." : "Rejected.",
            toolResult, approved, approverContext);

        var updatedDb = await factory.CreateAsync(tenantId, CancellationToken.None);
        var updatedRun = await updatedDb.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        var updatedTool = await updatedDb.AIAgentToolCalls.SingleAsync(x => x.AgentRunId == run.Id);
        var messages = await updatedDb.AIConversationMessages
            .Where(x => x.TurnId == run.TurnId).OrderBy(x => x.Sequence).ToListAsync();
        var events = await updatedDb.AIAgentRunEvents
            .Where(x => x.AgentRunId == run.Id).OrderBy(x => x.Sequence).ToListAsync();
        var outbox = await updatedDb.OutboxMessages
            .Where(x => x.EventType == "AgentRun.Queued" &&
                        x.PayloadJson.Contains(approvalId.ToString()))
            .FirstAsync();

        Assert.Equal(run.Id, resumed.Id);
        Assert.Equal(run.TurnId, resumed.TurnId);
        Assert.Equal(AIAgentRunStatus.Queued, updatedRun.Status);
        Assert.Equal(expectedToolStatus, updatedTool.Status);
        Assert.Equal(toolResult,
            protector.Unprotect(tenantId, "tool-result", toolCallId, updatedTool.ResultJson!));
        Assert.Equal(AIConversationContentType.ApprovalNotice, messages[^1].ContentType);
        Assert.Equal("RunApprovalResolved", events[^3].EventType);
        Assert.Equal("RunResumed", events[^2].EventType);
        Assert.Equal("RunQueued", events[^1].EventType);
        Assert.Contains(run.Id.ToString(), outbox.PayloadJson);
    }

    [Fact]
    public async Task Disconnecting_event_reader_does_not_cancel_or_change_queued_run()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var service = CreateService(factory, CreateProtector());
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var queued = await service.EnqueueAsync(
            tenantId, userId, conversationId, "Keep running", context);
        using var cancellation = new CancellationTokenSource();

        await using var events = service.StreamEventsAsync(
            tenantId, userId, queued.Id, cancellationToken: cancellation.Token)
            .GetAsyncEnumerator();
        Assert.True(await events.MoveNextAsync());
        Assert.Equal(AgentRuntimeEventType.RunQueued, events.Current.Type);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await events.MoveNextAsync());

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == queued.Id);
        Assert.Equal(AIAgentRunStatus.Queued, run.Status);
        Assert.Null(run.CancellationRequestedAt);
    }

    [Fact]
    public async Task External_event_is_deduplicated_and_resumes_the_same_run_atomically()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var protector = CreateProtector();
        var service = CreateService(factory, protector);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var queued = await service.EnqueueAsync(
            tenantId, userId, conversationId, "Wait for payment confirmation", context);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == queued.Id);
        var now = DateTimeOffset.UtcNow;
        var stateMachine = new AgentRunStateMachine();
        stateMachine.Transition(run, AIAgentRunStatus.Running, now);
        stateMachine.Transition(run, AIAgentRunStatus.WaitingForExternalEvent, now);
        await db.SaveChangesAsync();

        const string payload = "{\"paymentId\":\"pay-123\",\"status\":\"settled\"}";
        var receipt = await service.ResumeWithExternalEventAsync(
            tenantId, userId, run.Id, "payment-provider", "evt-123", payload, context);

        var afterFirstDelivery = await factory.CreateAsync(tenantId, CancellationToken.None);
        var resumedRun = await afterFirstDelivery.AIAgentRuns.SingleAsync(x => x.Id == run.Id);
        var messages = await afterFirstDelivery.AIConversationMessages
            .Where(x => x.TurnId == run.TurnId).OrderBy(x => x.Sequence).ToListAsync();
        var events = await afterFirstDelivery.AIAgentRunEvents
            .Where(x => x.AgentRunId == run.Id).OrderBy(x => x.Sequence).ToListAsync();
        var outboxCount = await afterFirstDelivery.OutboxMessages
            .CountAsync(x => x.EventType == "AgentRun.Queued");

        Assert.False(receipt.Duplicate);
        Assert.Equal(run.Id, receipt.Run.Id);
        Assert.Equal(run.TurnId, receipt.Run.TurnId);
        Assert.Equal(AIAgentRunStatus.Queued, resumedRun.Status);
        Assert.Equal(AIConversationMessageRole.System, messages[^1].Role);
        Assert.Equal(AIConversationContentType.SystemNotice, messages[^1].ContentType);
        Assert.Contains("protected payload", messages[^1].Content);
        Assert.DoesNotContain("pay-123", messages[^1].Content);
        Assert.Equal("ExternalEventReceived", events[^3].EventType);
        Assert.Equal("payment-provider", events[^3].EventSource);
        Assert.Equal("evt-123", events[^3].DeduplicationKey);
        var protectedEventPayload = protector.Unprotect(
            tenantId, "run-event", events[^3].Id, events[^3].PayloadJson);
        Assert.Contains("pay-123", protectedEventPayload);
        Assert.Equal("RunResumed", events[^2].EventType);
        Assert.Equal("RunQueued", events[^1].EventType);
        Assert.Equal(2, outboxCount);

        var duplicate = await service.ResumeWithExternalEventAsync(
            tenantId, userId, run.Id, "payment-provider", "evt-123", payload, context);
        Assert.True(duplicate.Duplicate);
        Assert.Equal(run.Id, duplicate.Run.Id);

        var afterDuplicate = await factory.CreateAsync(tenantId, CancellationToken.None);
        Assert.Equal(1, await afterDuplicate.AIAgentRunEvents.CountAsync(
            x => x.AgentRunId == run.Id && x.EventType == "ExternalEventReceived"));
        Assert.Equal(2, await afterDuplicate.OutboxMessages.CountAsync(
            x => x.EventType == "AgentRun.Queued"));
        Assert.Equal(2, await afterDuplicate.AIConversationMessages.CountAsync(
            x => x.TurnId == run.TurnId));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ResumeWithExternalEventAsync(
                tenantId, userId, run.Id, "payment-provider", "evt-123",
                "{\"paymentId\":\"pay-123\",\"status\":\"failed\"}", context));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ResumeWithExternalEventAsync(
                tenantId, userId, Guid.CreateVersion7(), "payment-provider", "evt-123",
                payload, context));
    }

    [Fact]
    public async Task Event_reader_finishes_when_run_requires_intervention()
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var protector = CreateProtector();
        var service = CreateService(factory, protector);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var queued = await service.EnqueueAsync(
            tenantId, userId, conversationId, "Check recovery", context);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == queued.Id);
        var now = DateTimeOffset.UtcNow;
        new AgentRunStateMachine().Transition(
            run, AIAgentRunStatus.Running, now);
        new AgentRunStateMachine().Transition(
            run, AIAgentRunStatus.RequiresIntervention, now,
            "agent.run.lease-expired", "Manual reconciliation is required.");
        var eventId = Guid.CreateVersion7();
        run.LastEventSequence++;
        db.AIAgentRunEvents.Add(new AIAgentRunEvent
        {
            Id = eventId,
            TenantId = tenantId,
            AgentRunId = run.Id,
            Sequence = run.LastEventSequence,
            EventType = "RunRequiresIntervention",
            PayloadJson = protector.Protect(
                tenantId, "run-event", eventId, "{\"errorCode\":\"agent.run.lease-expired\"}"),
            CreatedAt = now
        });
        await db.SaveChangesAsync();

        var received = new List<AgentRuntimeEvent>();
        await foreach (var item in service.StreamEventsAsync(
                           tenantId, userId, queued.Id))
            received.Add(item);

        Assert.Equal(2, received.Count);
        Assert.Equal(AgentRuntimeEventType.RunQueued, received[0].Type);
        Assert.Equal(AgentRuntimeEventType.RunRequiresIntervention, received[1].Type);
        Assert.Equal("agent.run.lease-expired", received[1].ErrorCode);
    }

    [Theory]
    [InlineData(AIAgentRunStatus.WaitingForInput, "RunWaitingForInput", AgentRuntimeEventType.RunWaitingForInput)]
    [InlineData(AIAgentRunStatus.WaitingForApproval, "RunWaitingForApproval", AgentRuntimeEventType.RunWaitingForApproval)]
    [InlineData(AIAgentRunStatus.WaitingForExternalEvent, "RunWaitingForExternalEvent", AgentRuntimeEventType.RunWaitingForExternalEvent)]
    [InlineData(AIAgentRunStatus.Paused, "RunPaused", AgentRuntimeEventType.RunPaused)]
    [InlineData(AIAgentRunStatus.Cancelled, "RunCancelled", AgentRuntimeEventType.RunCancelled)]
    [InlineData(AIAgentRunStatus.RequiresIntervention, "RunRequiresIntervention", AgentRuntimeEventType.RunRequiresIntervention)]
    public async Task Event_reader_preserves_distinct_run_lifecycle_events(
        AIAgentRunStatus targetStatus,
        string eventType,
        AgentRuntimeEventType expectedEventType)
    {
        using var factory = new InMemoryTenantDbContextFactory();
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var conversationId = Guid.CreateVersion7();
        await SeedConversationAsync(factory, tenantId, userId, conversationId);
        var protector = CreateProtector();
        var service = CreateService(factory, protector);
        var context = new CapabilityExecutionContext(
            tenantId,
            new ActorContext(userId, null, "Test User", true),
            new CallerContext(CapabilityCallerType.UI),
            Guid.CreateVersion7());
        var queued = await service.EnqueueAsync(
            tenantId, userId, conversationId, "Read lifecycle", context);

        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        var run = await db.AIAgentRuns.SingleAsync(x => x.Id == queued.Id);
        var now = DateTimeOffset.UtcNow;
        var stateMachine = new AgentRunStateMachine();
        stateMachine.Transition(run, AIAgentRunStatus.Running, now);
        if (targetStatus == AIAgentRunStatus.Cancelled)
            stateMachine.Transition(run, AIAgentRunStatus.CancelRequested, now);
        stateMachine.Transition(
            run, targetStatus, now,
            targetStatus == AIAgentRunStatus.RequiresIntervention ? "agent.run.review" : null,
            targetStatus == AIAgentRunStatus.RequiresIntervention ? "Review required." : null);
        var eventId = Guid.CreateVersion7();
        run.LastEventSequence++;
        db.AIAgentRunEvents.Add(new AIAgentRunEvent
        {
            Id = eventId,
            TenantId = tenantId,
            AgentRunId = run.Id,
            Sequence = run.LastEventSequence,
            EventType = eventType,
            PayloadJson = protector.Protect(
                tenantId, "run-event", eventId, "{\"errorCode\":\"agent.run.review\"}"),
            CreatedAt = now
        });
        await db.SaveChangesAsync();

        var received = new List<AgentRuntimeEvent>();
        await foreach (var item in service.StreamEventsAsync(tenantId, userId, queued.Id))
            received.Add(item);

        Assert.Equal(2, received.Count);
        Assert.Equal(expectedEventType, received[1].Type);
    }

    private static AgentRunQueueService CreateService(
        ITenantDbContextFactory factory,
        AgentDataProtector protector)
    {
        var definition = new AgentDefinition(
            "crm-assistant", "CRM Assistant", "Test agent", "1.0", "default",
            "You are a test assistant.", [],
            new AgentExecutionPolicy());
        return new AgentRunQueueService(
            factory,
            new AgentDefinitionRegistry([definition]),
            protector,
            new AgentRunStateMachine(),
            TimeProvider.System);
    }

    private static AgentDataProtector CreateProtector() =>
        new(new EphemeralDataProtectionProvider());

    private static async Task SeedConversationAsync(
        ITenantDbContextFactory factory,
        Guid tenantId,
        Guid userId,
        Guid conversationId)
    {
        var db = await factory.CreateAsync(tenantId, CancellationToken.None);
        db.AIConversations.Add(new AIConversation
        {
            Id = conversationId,
            TenantId = tenantId,
            OwnerUserId = userId,
            AgentId = "crm-assistant",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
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
