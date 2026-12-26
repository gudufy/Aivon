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
        services.TryAddScoped<AgentRunExecutionSignals>();
        services.TryAddScoped<AgentCapabilityToolFactory>();
        services.TryAddScoped<AgentConversationService>();
        services.TryAddScoped<IAgentContextManager, AgentContextManager>();
        services.TryAddScoped<IAgentContextReducer, AgentContextReducer>();
        services.TryAddScoped<IAgentContextSnapshotWriter, AgentContextSnapshotWriter>();
        services.TryAddScoped<AgentRunApplicationService>();
        services.TryAddScoped<AgentRunQueueService>();
        services.TryAddScoped<AgentApprovalApplicationService>();
        services.TryAddScoped<AgentRunWorkerExecutor>();
        services.TryAddScoped<IAgentRuntime, MafAgentRuntime>();
        services.AddHostedService<AgentTaskWorker>();
        return services;
    }
}
