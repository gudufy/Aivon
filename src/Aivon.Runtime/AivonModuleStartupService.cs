using Aivon.Modules;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
namespace Aivon.Runtime;
internal sealed class AivonModuleStartupService(IEnumerable<IAivonModule> modules, IServiceScopeFactory scopeFactory, AivonRuntimeState runtimeState, ILogger<AivonModuleStartupService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            foreach (var module in modules) { logger.LogInformation("Initializing Aivon module {ModuleId}", module.Descriptor.Id); await module.InitializeAsync(scope.ServiceProvider, cancellationToken); }
            runtimeState.MarkReady(); logger.LogInformation("Aivon runtime is ready.");
        }
        catch { runtimeState.MarkFailed(); throw; }
    }
    public Task StopAsync(CancellationToken cancellationToken) { runtimeState.MarkStopping(); return Task.CompletedTask; }
}
