using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
namespace Aivon.Capabilities;
public sealed record CapabilityRegistration(CapabilityDescriptor Descriptor, Type InputType, Type OutputType, Type HandlerType);
public sealed class CapabilityRegistry(IEnumerable<CapabilityRegistration> registrations)
{
    private readonly IReadOnlyDictionary<string, CapabilityRegistration> _items = registrations.ToDictionary(x => x.Descriptor.Id, StringComparer.OrdinalIgnoreCase);
    public bool TryGet(string id, out CapabilityRegistration registration) => _items.TryGetValue(id, out registration!);
    public IReadOnlyCollection<CapabilityDescriptor> Descriptors => _items.Values.Select(x => x.Descriptor).ToArray();
}
public static class CapabilityServiceCollectionExtensions
{
    public static IServiceCollection AddAivonCapabilities(this IServiceCollection services)
    {
        services.TryAddSingleton<CapabilityRegistry>(); services.TryAddScoped<ICapabilityExecutor, CapabilityExecutor>(); services.TryAddScoped<ICapabilityAuthorizer, DenyAllCapabilityAuthorizer>(); return services;
    }
    public static IServiceCollection AddCapability<TInput, TOutput, THandler>(this IServiceCollection services, CapabilityDescriptor descriptor)
        where THandler : class, ICapabilityHandler<TInput, TOutput>
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        services.AddSingleton(new CapabilityRegistration(descriptor, typeof(TInput), typeof(TOutput), typeof(THandler)));
        services.AddScoped<THandler>(); return services;
    }
}
internal sealed class DenyAllCapabilityAuthorizer : ICapabilityAuthorizer
{
    public ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken) => ValueTask.FromResult(false);
}
