using Aivon.ControlPlane.Persistence;
using Aivon.Crm.Application.Customers;
using Aivon.Crm.Infrastructure;
using Aivon.Crm.Metadata;
using Aivon.Metadata;
using Aivon.Modules;
using Microsoft.Extensions.DependencyInjection;

namespace Aivon.Crm;

public sealed class CrmModule : IAivonModule
{
    public AivonModuleDescriptor Descriptor { get; } = new("company.crm");

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ITenantModelContributor, CrmTenantModelContributor>();
        services.AddScoped<ICustomerOwnerAssignmentService, CustomerOwnerAssignmentService>();
        services.AddEntityMetadata(CustomerMetadata.Create());
    }

    public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
