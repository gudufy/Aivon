namespace Aivon.ControlPlane.Events;

public sealed record OutboxEvent(
    Guid Id,
    Guid TenantId,
    string EventType,
    string PayloadJson,
    DateTimeOffset OccurredAt);

public sealed record OutboxDispatchResult(
    Guid TenantId,
    int ClaimedCount,
    int PublishedCount,
    int FailedCount,
    string? Error = null);

public interface IOutboxEventPublisher
{
    ValueTask PublishAsync(OutboxEvent message, CancellationToken cancellationToken);
}

public interface IOutboxDispatcher
{
    Task<OutboxDispatchResult> DispatchTenantAsync(
        Guid tenantId,
        int batchSize = 50,
        CancellationToken cancellationToken = default);
}

public interface IOutboxBatchDispatcher
{
    Task<IReadOnlyList<OutboxDispatchResult>> DispatchAllAsync(
        int maxConcurrency = 4,
        int batchSize = 50,
        CancellationToken cancellationToken = default);
}

internal sealed class MissingOutboxEventPublisher : IOutboxEventPublisher
{
    public ValueTask PublishAsync(OutboxEvent message, CancellationToken cancellationToken) =>
        ValueTask.FromException(new InvalidOperationException(
            "No IOutboxEventPublisher is configured. Register a durable publisher before enabling the outbox worker."));
}
