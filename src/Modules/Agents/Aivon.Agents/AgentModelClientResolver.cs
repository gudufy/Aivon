using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.Agents.Runtime;

public interface IAgentModelClientResolver
{
    IChatClient? GetClient(string modelKey);
}

public sealed class KeyedAgentModelClientResolver(IServiceProvider services) : IAgentModelClientResolver
{
    public IChatClient? GetClient(string modelKey) =>
        services.GetKeyedService<IChatClient>(modelKey) ??
        (string.Equals(modelKey, "default", StringComparison.OrdinalIgnoreCase)
            ? services.GetService<IChatClient>()
            : null);
}
