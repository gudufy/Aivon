using Aivon.Abstractions.Authorization;
using Aivon.Capabilities;
using Aivon.ControlPlane.Persistence;
using Aivon.ControlPlane.Authorization;
using Aivon.Crm.Application.Customers;
using Aivon.Crm.Domain;
using Aivon.Crm.Infrastructure;
using Aivon.Crm.Metadata;
using Aivon.Metadata;
using Aivon.Forms;
using Aivon.Modules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Crm;

public sealed class CrmModule : IAivonModule
{
    public AivonModuleDescriptor Descriptor { get; } = new("company.crm");

    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ITenantModelContributor, CrmTenantModelContributor>();
        services.AddScoped<ICustomerOwnerAssignmentService, CustomerOwnerAssignmentService>();
        services.AddScoped<IResourceDataScopePolicy<Customer>, CustomerDataScopePolicy>();
        services.AddScoped<CustomerFieldPermissionPolicy>();
        var customerMetadata = CustomerMetadata.Create();
        services.AddEntityMetadata(customerMetadata);
        foreach (var relatedEntity in CustomerRelatedMetadata.Create())
            services.AddEntityMetadata(relatedEntity);
        services.AddQueryDefinition(new QueryDefinition(
            Id: "crm.customer.default",
            EntityId: "crm.customer",
            Name: "default",
            DisplayName: "客户列表",
            Columns:
            [
                new("Code", Order: 0, Width: 150),
                new("Name", Order: 1, Width: 240),
                new("Type", Order: 2, Width: 120),
                new("Status", Order: 3, Width: 100),
                new("OwnerUserId", Order: 4, Width: 180)
            ],
            Filters:
            [
                new("Code", [QueryFilterOperator.Contains]),
                new("Name", [QueryFilterOperator.Contains]),
                new("Type", [QueryFilterOperator.Equals]),
                new("Status", [QueryFilterOperator.Equals]),
                new("OwnerUserId", [QueryFilterOperator.Equals])
            ],
            DefaultSorting: [new("Name"), new("Code")],
            PageSize: 20,
            MaximumPageSize: 100,
            RequiredPermission: "crm.customer.view",
            SearchCapabilityId: "crm.customer.search")
        {
            SearchArgumentMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Code"] = "keyword",
                ["Name"] = "keyword",
                ["Type"] = "type",
                ["Status"] = "status",
                ["OwnerUserId"] = "ownerUserId"
            }
        });
        var formGenerator = new DefaultFormDefinitionGenerator();
        var createForm = formGenerator.Generate(
            customerMetadata, FormPurpose.Create, "crm.customer.create");
        services.AddFormDefinition(ExcludeFields(
            createForm, "OwnerUserId", "OrganizationId", "Status"));

        var editForm = formGenerator.Generate(
            customerMetadata, FormPurpose.Edit, "crm.customer.update");
        services.AddFormDefinition(ExcludeFields(
            editForm, "Type", "OwnerUserId", "OrganizationId", "Status"));

        services.AddFormDefinition(formGenerator.Generate(
            customerMetadata, FormPurpose.View));
        services.AddPermissionDefinition("crm.customer.view", "查看客户", "company.crm");
        services.AddPermissionDefinition("crm.customer.create", "创建客户", "company.crm");
        services.AddPermissionDefinition("crm.customer.update", "修改客户", "company.crm");
        services.AddPermissionDefinition("crm.customer.disable", "停用客户", "company.crm");
        services.AddPermissionDefinition("crm.customer.assign-owner", "分配客户负责人", "company.crm");

        services.AddAivonCapabilities();
        services.AddCapability<CreateCustomerInput, CustomerDetail, CreateCustomerHandler>(
            new CapabilityDescriptor(
                "crm.customer.create",
                "创建客户",
                "在当前租户中创建客户基础资料。",
                RequiredPermission: "crm.customer.create",
                RiskLevel: CapabilityRiskLevel.Medium)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.API |
                           CapabilityExposure.MCP | CapabilityExposure.Workflow,
                RequiresIdempotencyKey = true
            });
        services.AddCapability<UpdateCustomerInput, CustomerDetail?, UpdateCustomerHandler>(
            new CapabilityDescriptor(
                "crm.customer.update",
                "修改客户",
                "修改当前租户内客户基础资料。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Medium)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.API |
                           CapabilityExposure.MCP | CapabilityExposure.Workflow
            });
        services.AddCapability<DisableCustomerInput, bool, DisableCustomerHandler>(
            new CapabilityDescriptor(
                "crm.customer.disable",
                "停用客户",
                "停用当前租户内的客户。",
                RequiredPermission: "crm.customer.disable",
                RiskLevel: CapabilityRiskLevel.High)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow
            });
        services.AddCapability<AssignCustomerOwnerInput, bool, AssignCustomerOwnerHandler>(
            new CapabilityDescriptor(
                "crm.customer.assign-owner",
                "分配客户负责人",
                "将当前租户的客户分配给有效租户成员。",
                RequiredPermission: "crm.customer.assign-owner",
                RiskLevel: CapabilityRiskLevel.Medium)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow
            });
        services.AddCapability<CreateCustomerContactInput, CustomerContactDetail, CreateCustomerContactHandler>(
            new CapabilityDescriptor(
                "crm.customer-contact.create",
                "新增客户联系人",
                "为当前租户内的客户新增联系人。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Medium)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow,
                RequiresIdempotencyKey = true
            });
        services.AddCapability<UpdateCustomerContactInput, CustomerContactDetail?, UpdateCustomerContactHandler>(
            new CapabilityDescriptor(
                "crm.customer-contact.update",
                "修改客户联系人",
                "修改指定客户下的联系人资料。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Medium)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow
            });
        services.AddCapability<DisableCustomerContactInput, bool, DisableCustomerContactHandler>(
            new CapabilityDescriptor(
                "crm.customer-contact.disable",
                "停用客户联系人",
                "软停用指定客户下的联系人，不物理删除历史记录。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Medium)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow
            });
        services.AddCapability<AddCustomerFollowUpInput, Guid, AddCustomerFollowUpHandler>(
            new CapabilityDescriptor(
                "crm.customer.follow-up.add",
                "新增客户跟进",
                "向客户跟进历史追加一条不可覆盖的跟进记录。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.API |
                           CapabilityExposure.MCP | CapabilityExposure.Workflow,
                RequiresIdempotencyKey = true
            });
        services.AddCapability<CreateCustomerTagInput, CustomerTagDetail, CreateCustomerTagHandler>(
            new CapabilityDescriptor(
                "crm.customer-tag.create",
                "创建客户标签",
                "在当前租户创建客户标签。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow,
                RequiresIdempotencyKey = true
            });
        services.AddCapability<SearchCustomerContactsInput, CustomerContactSearchResult, SearchCustomerContactsHandler>(
            new CapabilityDescriptor(
                "crm.customer-contact.search",
                "查询客户联系人",
                "按客户、姓名、主要联系人和状态分页查询联系人。",
                RequiredPermission: "crm.customer.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API
            });
        services.AddCapability<SearchCustomerFollowUpsInput, CustomerFollowUpSearchResult, SearchCustomerFollowUpsHandler>(
            new CapabilityDescriptor(
                "crm.customer-follow-up.search",
                "查询客户跟进记录",
                "按客户、跟进方式和内容分页查询跟进历史。",
                RequiredPermission: "crm.customer.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API
            });
        services.AddCapability<SearchCustomerTagsInput, CustomerTagSearchResult, SearchCustomerTagsHandler>(
            new CapabilityDescriptor(
                "crm.customer-tag.search",
                "查询客户标签",
                "按关键字分页查询当前租户的客户标签。",
                RequiredPermission: "crm.customer.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API |
                           CapabilityExposure.Agent | CapabilityExposure.MCP | CapabilityExposure.Workflow
            });
        services.AddCapability<ChangeCustomerTagInput, bool, ChangeCustomerTagHandler>(
            new CapabilityDescriptor(
                "crm.customer-tag.change",
                "调整客户标签",
                "为当前租户客户添加或移除标签。",
                RequiredPermission: "crm.customer.update",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.API | CapabilityExposure.Workflow
            });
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

    private static FormDefinition ExcludeFields(FormDefinition form, params string[] excludedNames)
    {
        var excluded = excludedNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fields = form.Fields.Where(field => !excluded.Contains(field.Name)).ToArray();
        var visibleNames = fields.Select(field => field.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sections = form.Sections.Select(section => section with
        {
            FieldNames = section.FieldNames.Where(visibleNames.Contains).ToArray()
        }).ToArray();
        return form with { Fields = fields, Sections = sections };
    }

    public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
