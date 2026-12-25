using Microsoft.Extensions.DependencyInjection;
namespace Aivon.Capabilities;
internal sealed class CapabilityExecutor(CapabilityRegistry registry, IServiceProvider services, ICapabilityAuthorizer authorizer) : ICapabilityExecutor
{
    public async ValueTask<TOutput> ExecuteAsync<TInput, TOutput>(string capabilityId, TInput input, CapabilityExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (!registry.TryGet(capabilityId, out var registration)) throw new KeyNotFoundException($"Capability '{capabilityId}' is not registered.");
        if (registration.InputType != typeof(TInput) || registration.OutputType != typeof(TOutput)) throw new InvalidOperationException($"The input/output contract for '{capabilityId}' does not match.");
        if (!await authorizer.AuthorizeAsync(registration.Descriptor, context, cancellationToken)) throw new UnauthorizedAccessException($"The caller is not authorized to execute '{capabilityId}'.");
        var handler = services.GetRequiredService(registration.HandlerType);
        var contract = typeof(ICapabilityHandler<TInput, TOutput>);
        if (!contract.IsInstanceOfType(handler)) throw new InvalidOperationException($"Handler for '{capabilityId}' does not implement the required contract.");
        return await ((ICapabilityHandler<TInput, TOutput>)handler).HandleAsync(input, context, cancellationToken);
    }
}
