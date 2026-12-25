using Aivon.ControlPlane.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Aivon.ControlPlane.Events;

internal sealed class TenantOutboxDispatcher(
    ITenantDbContextFactory tenantDbContextFactory,
    IOutboxEventPublisher publisher,
    TimeProvider timeProvider,
    ILogger<TenantOutboxDispatcher> logger) : IOutboxDispatcher
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MaximumBackoff = TimeSpan.FromMinutes(15);

    public async Task<OutboxDispatchResult> DispatchTenantAsync(
        Guid tenantId,
        int batchSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant ID cannot be empty.", nameof(tenantId));
        if (batchSize is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(batchSize));

        await using var db = await tenantDbContextFactory.CreateAsync(tenantId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var messages = await db.OutboxMessages
            .Where(x => x.ProcessedAt == null &&
                        (x.NextAttemptAt == null || x.NextAttemptAt <= now) &&
                        (x.LeaseExpiresAt == null || x.LeaseExpiresAt <= now))
            .OrderBy(x => x.OccurredAt)
            .ThenBy(x => x.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        if (messages.Count == 0)
            return new OutboxDispatchResult(tenantId, 0, 0, 0);

        var workerId = Guid.CreateVersion7();
        foreach (var message in messages)
        {
            message.LeaseOwner = workerId;
            message.LeaseExpiresAt = now.Add(LeaseDuration);
            message.LastAttemptAt = now;
            message.Attempts++;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another worker won the rowversion lease race. Nothing in this batch is published.
            return new OutboxDispatchResult(tenantId, messages.Count, 0, 0);
        }

        var published = 0;
        var failed = 0;
        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await publisher.PublishAsync(
                    new OutboxEvent(message.Id, tenantId, message.EventType, message.PayloadJson, message.OccurredAt),
                    cancellationToken);

                message.ProcessedAt = timeProvider.GetUtcNow();
                message.LeaseOwner = null;
                message.LeaseExpiresAt = null;
                message.NextAttemptAt = null;
                message.LastError = null;
                await db.SaveChangesAsync(cancellationToken);
                published++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                message.LastError = Truncate(exception.ToString(), 2000);
                message.NextAttemptAt = timeProvider.GetUtcNow().Add(GetBackoff(message.Attempts));
                message.LeaseOwner = null;
                message.LeaseExpiresAt = null;
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                    failed++;
                }
                catch (DbUpdateConcurrencyException concurrencyException)
                {
                    logger.LogWarning(concurrencyException,
                        "Outbox message {OutboxMessageId} lease changed while recording a failed publish.", message.Id);
                }

                logger.LogWarning(exception,
                    "Outbox message {OutboxMessageId} for tenant {TenantId} failed; next attempt is scheduled for {NextAttemptAt}.",
                    message.Id, tenantId, message.NextAttemptAt);
            }
        }

        return new OutboxDispatchResult(tenantId, messages.Count, published, failed);
    }

    private static TimeSpan GetBackoff(int attempts)
    {
        var seconds = Math.Min(MaximumBackoff.TotalSeconds, Math.Pow(2, Math.Clamp(attempts, 1, 10)));
        return TimeSpan.FromSeconds(seconds);
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];
}
