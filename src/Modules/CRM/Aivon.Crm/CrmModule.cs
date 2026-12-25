using Aivon.Capabilities;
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

        services.AddAivonCapabilities();
        services.AddCapability<SearchCustomersInput, CustomerSearchResult, SearchCustomersHandler>(
            new CapabilityDescriptor(
                "crm.customer.search",
                "查询客户",
                "按关键字、类型、状态和负责人查询当前租户客户。",
                RequiredPermission: "crm.customer.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.API |
                           CapabilityExposure.MCP | CapabilityExposure.Workflow
            });
        services.AddCapability<GetCustomerInput, CustomerDetail?, GetCustomerHandler>(
            new CapabilityDescriptor(
                "crm.customer.get",
                "获取客户详情",
                "获取当前租户内指定客户及其联系人。",
                RequiredPermission: "crm.customer.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.API |
                           CapabilityExposure.MCP | CapabilityExposure.Workflow
            });
    }

    public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
