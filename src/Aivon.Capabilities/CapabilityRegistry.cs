using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Capabilities;

public delegate ValueTask<object?> CapabilityHandlerInvoker(
    IServiceProvider services,
    object input,
    CapabilityExecutionContext context,
    CancellationToken cancellationToken);

public sealed record CapabilityRegistration(
    CapabilityDescriptor Descriptor,
    Type InputType,
    Type OutputType,
    Type HandlerType,
    CapabilityHandlerInvoker Invoke);

public sealed class CapabilityRegistry(IEnumerable<CapabilityRegistration> registrations)
{
    private readonly IReadOnlyDictionary<string, CapabilityRegistration> _items =
        registrations.ToDictionary(x => x.Descriptor.Id, StringComparer.OrdinalIgnoreCase);

    public bool TryGet(string id, out CapabilityRegistration registration) =>
        _items.TryGetValue(id, out registration!);

    public IReadOnlyCollection<CapabilityDescriptor> Descriptors =>
        _items.Values.Select(x => x.Descriptor).ToArray();
}

public static class CapabilityServiceCollectionExtensions
{
    public static IServiceCollection AddAivonCapabilities(this IServiceCollection services)
    {
        services.TryAddSingleton<CapabilityRegistry>();
        services.TryAddScoped<ICapabilityExecutor, CapabilityExecutor>();
        services.TryAddScoped<ICapabilityAuthorizer, DenyAllCapabilityAuthorizer>();
        services.TryAddScoped<ICapabilityTransactionBehavior, MissingCapabilityTransactionBehavior>();
        services.TryAddScoped<ICapabilityApprovalService, MissingCapabilityApprovalService>();
        services.TryAddSingleton<ICapabilityApprovalPolicyEvaluator, DefaultCapabilityApprovalPolicyEvaluator>();
        return services;
    }

    public static IServiceCollection AddCapability<TInput, TOutput, THandler>(
        this IServiceCollection services,
        CapabilityDescriptor descriptor)
        where THandler : class, ICapabilityHandler<TInput, TOutput>
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (string.IsNullOrWhiteSpace(descriptor.Id))
            throw new ArgumentException("Capability ID cannot be empty.", nameof(descriptor));
        if (descriptor.Version < 1)
            throw new ArgumentOutOfRangeException(nameof(descriptor), "Capability version must be positive.");
        if (descriptor.Timeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(descriptor), "Capability timeout must be positive.");
        if (descriptor.MaxInputBytes < 1)
            throw new ArgumentOutOfRangeException(nameof(descriptor), "Maximum input size must be positive.");
        if (descriptor.Exposure == CapabilityExposure.None)
            throw new ArgumentException("A capability must declare at least one exposure.", nameof(descriptor));

        static async ValueTask<object?> Invoke(
            IServiceProvider provider,
            object input,
            CapabilityExecutionContext context,
            CancellationToken cancellationToken)
        {
            var handler = provider.GetRequiredService<THandler>();
            return await handler.HandleAsync((TInput)input, context, cancellationToken);
        }

        services.AddSingleton(new CapabilityRegistration(
            descriptor, typeof(TInput), typeof(TOutput), typeof(THandler), Invoke));
        services.AddScoped<THandler>();
        return services;
    }
}

internal sealed class DenyAllCapabilityAuthorizer : ICapabilityAuthorizer
{
    public ValueTask<bool> AuthorizeAsync(
        CapabilityDescriptor capability,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken) =>
        ValueTask.FromResult(false);
}

internal sealed class MissingCapabilityTransactionBehavior : ICapabilityTransactionBehavior
{
    public ValueTask<ICapabilityTransactionScope> BeginAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        Guid operationId,
        CancellationToken cancellationToken) =>
        ValueTask.FromException<ICapabilityTransactionScope>(
            new InvalidOperationException("Command capabilities require a tenant transaction, audit and outbox provider."));
}

internal sealed class DefaultCapabilityApprovalPolicyEvaluator : ICapabilityApprovalPolicyEvaluator
{
    public ValueTask<bool> RequiresApprovalAsync(
        CapabilityDescriptor capability,
        object input,
        CapabilityExecutionContext context,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var required = capability.RequiresApproval || (capability.ApprovalPolicy switch
        {
            ApprovalPolicyType.None => false,
            ApprovalPolicyType.Always => true,
            ApprovalPolicyType.Conditional => (int)capability.RiskLevel >= (int)CapabilityRiskLevel.High,
            _ => true
        });
        return ValueTask.FromResult(required);
    }
}

internal sealed class MissingCapabilityApprovalService : ICapabilityApprovalService
{
    private static InvalidOperationException Missing() =>
        new("This capability requires an approval provider, which is not configured.");

    public ValueTask<CapabilityApprovalRequestResult> CreateRequestAsync(
        CapabilityDescriptor capability, object input, CapabilityExecutionContext context,
        Guid operationId, CancellationToken cancellationToken) =>
        ValueTask.FromException<CapabilityApprovalRequestResult>(Missing());

    public ValueTask<CapabilityApprovalSnapshot> GetApprovedSnapshotAsync(
        Guid approvalId, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
        ValueTask.FromException<CapabilityApprovalSnapshot>(Missing());

    public ValueTask ApproveAsync(Guid approvalId, string? comment, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
        ValueTask.FromException(Missing());

    public ValueTask RejectAsync(Guid approvalId, string? comment, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
        ValueTask.FromException(Missing());

    public ValueTask CancelAsync(Guid approvalId, string? comment, CapabilityExecutionContext context, CancellationToken cancellationToken) =>
        ValueTask.FromException(Missing());
}
