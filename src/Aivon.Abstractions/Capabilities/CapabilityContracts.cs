namespace Aivon.Capabilities;
public sealed record CapabilityDescriptor(string Id, string Name, string Description, int Version = 1, string? RequiredPermission = null, CapabilityRiskLevel RiskLevel = CapabilityRiskLevel.Low);
public enum CapabilityRiskLevel { Low, Medium, High, Critical }
public sealed record CapabilityExecutionContext(Guid TenantId, Guid ActorId, string Caller, Guid CorrelationId);
public interface ICapabilityHandler<in TInput, TOutput> { ValueTask<TOutput> HandleAsync(TInput input, CapabilityExecutionContext context, CancellationToken cancellationToken); }
public interface ICapabilityAuthorizer { ValueTask<bool> AuthorizeAsync(CapabilityDescriptor capability, CapabilityExecutionContext context, CancellationToken cancellationToken); }
public interface ICapabilityExecutor { ValueTask<TOutput> ExecuteAsync<TInput, TOutput>(string capabilityId, TInput input, CapabilityExecutionContext context, CancellationToken cancellationToken = default); }
