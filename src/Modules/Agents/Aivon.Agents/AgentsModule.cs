using Aivon.Modules;
using Aivon.Agents.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.Agents;

public sealed class AgentsModule : IAivonModule
{
    public AivonModuleDescriptor Descriptor { get; } = new("platform.agents", ["company.crm"]);

    public void ConfigureServices(IServiceCollection services) =>
        services.AddAivonAgents();

    public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
