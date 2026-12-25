using Aivon.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Agents.Runtime;

public sealed class AgentDefinitionRegistry(IEnumerable<AgentDefinition> definitions) : IAgentRegistry
{
    private readonly IReadOnlyDictionary<(string AgentId, string Version), AgentDefinition> _versions =
        definitions.ToDictionary(
            x => (x.Id, x.Version),
            x => x,
            new AgentDefinitionKeyComparer());

    private readonly IReadOnlyDictionary<string, AgentDefinition> _latest =
        definitions.GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.Last(), StringComparer.OrdinalIgnoreCase);

    public AgentDefinition? Get(string agentId) =>
        _latest.GetValueOrDefault(agentId);

    public IReadOnlyList<AgentDefinition> GetAll() => _latest.Values.ToArray();

    public AgentDefinition? GetVersion(string agentId, string version) =>
        _versions.GetValueOrDefault((agentId, version));

    private sealed class AgentDefinitionKeyComparer : IEqualityComparer<(string AgentId, string Version)>
    {
        public bool Equals((string AgentId, string Version) x, (string AgentId, string Version) y) =>
            string.Equals(x.AgentId, y.AgentId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Version, y.Version, StringComparison.Ordinal);

        public int GetHashCode((string AgentId, string Version) value) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(value.AgentId),
                StringComparer.Ordinal.GetHashCode(value.Version));
    }
}

public static class AgentDefinitionServiceCollectionExtensions
{
    public static IServiceCollection AddAgentDefinition(
        this IServiceCollection services,
        AgentDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        services.AddSingleton(definition);
        services.TryAddSingleton<IAgentRegistry, AgentDefinitionRegistry>();
        return services;
    }
}
