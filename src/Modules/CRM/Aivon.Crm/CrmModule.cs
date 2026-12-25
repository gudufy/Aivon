using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Infrastructure;
using Aivon.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.Crm;

public sealed class CrmModule : IAivonModule
{
    public AivonModuleDescriptor Descriptor { get; } = new("company.crm");
    public void ConfigureServices(IServiceCollection services) =>
        services.AddScoped<ITenantModelContributor, CrmTenantModelContributor>();
    public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
