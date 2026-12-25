using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.ControlPlane.Events;

public static class OutboxServiceCollectionExtensions
{
    /// <summary>
    /// Enables background Outbox dispatch. The host must register a durable
    /// IOutboxEventPublisher before starting the worker.
    /// </summary>
    public static IServiceCollection AddAivonOutboxDispatching(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IOutboxEventPublisher, MissingOutboxEventPublisher>();
        services.AddScoped<IOutboxDispatcher, TenantOutboxDispatcher>();
        services.AddScoped<IOutboxBatchDispatcher, TenantOutboxBatchDispatcher>();
        services.AddHostedService<OutboxDispatchWorker>();
        return services;
    }
}
