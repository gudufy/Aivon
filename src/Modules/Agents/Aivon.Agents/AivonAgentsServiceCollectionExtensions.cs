using Aivon.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Agents.Runtime;

public static class AivonAgentsServiceCollectionExtensions
{
    public static IServiceCollection AddAivonAgents(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IAgentRegistry, AgentDefinitionRegistry>();
        services.TryAddSingleton<IAgentModelClientResolver, KeyedAgentModelClientResolver>();
        services.TryAddSingleton<AgentDataProtector>();
        services.TryAddScoped<AgentCapabilityToolFactory>();
        services.TryAddScoped<IAgentRuntime, MafAgentRuntime>();
        return services;
    }

    public static IServiceCollection AddAgentDefinition(
        this IServiceCollection services,
        AgentDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definition);
        services.AddSingleton(definition);
        services.TryAddSingleton<IAgentRegistry, AgentDefinitionRegistry>();
        return services;
    }
}
