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
        services.TryAddSingleton<AgentRunCancellationRegistry>();
        services.TryAddSingleton<AgentRunStateMachine>();
        services.TryAddScoped<AgentRunLeaseManager>();
        services.TryAddScoped<IAgentModelClientResolver, KeyedAgentModelClientResolver>();
        services.TryAddSingleton<AgentDataProtector>();
        services.TryAddScoped<AgentCapabilityToolFactory>();
        services.TryAddScoped<AgentConversationService>();
        services.TryAddScoped<AgentRunApplicationService>();
        services.TryAddScoped<IAgentRuntime, MafAgentRuntime>();
        return services;
    }
}
