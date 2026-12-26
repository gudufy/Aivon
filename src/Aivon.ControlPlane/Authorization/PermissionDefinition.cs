using Microsoft.Extensions.DependencyInjection;

namespace Aivon.ControlPlane.Authorization;

public sealed record PermissionDefinition(string Code, string Name, string ModuleId);

public interface IPermissionDefinitionSynchronizer
{
    Task SyncAsync(CancellationToken cancellationToken = default);
}

public static class PermissionDefinitionServiceCollectionExtensions
{
    public static IServiceCollection AddPermissionDefinition(
        this IServiceCollection services,
        string code,
        string name,
        string moduleId)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        services.AddSingleton(new PermissionDefinition(code.Trim(), name.Trim(), moduleId.Trim()));
        return services;
    }
}
