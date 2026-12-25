using Aivon.Capabilities;
using Aivon.ControlPlane.Authorization;
using Aivon.Forms.Application;
using Aivon.Modules;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aivon.Forms;

public sealed class FormsModule : IAivonModule
{
    public AivonModuleDescriptor Descriptor { get; } = new("platform.forms", ["company.crm"]);

    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDataProtection();
        services.AddAivonCapabilities();
        services.AddScoped<FormInstanceDataProtector>();

        services.AddPermissionDefinition("forms.instance.create", "创建表单草稿", "platform.forms");
        services.AddPermissionDefinition("forms.instance.save", "保存表单草稿", "platform.forms");
        services.AddPermissionDefinition("forms.instance.view", "查看表单草稿", "platform.forms");
        services.AddPermissionDefinition("forms.instance.cancel", "取消表单草稿", "platform.forms");

        services.AddCapability<CreateFormInstanceInput, FormInstanceDetail, CreateFormInstanceHandler>(
            new CapabilityDescriptor(
                "form.instance.create",
                "创建表单草稿",
                "创建归属当前用户的租户表单草稿。",
                RequiredPermission: "forms.instance.create",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.Workflow,
                RequiresIdempotencyKey = true
            });

        services.AddCapability<SaveFormInstanceInput, FormInstanceDetail, SaveFormInstanceHandler>(
            new CapabilityDescriptor(
                "form.instance.save",
                "保存表单草稿",
                "保存当前用户的表单草稿，并检查 DataVersion 与 RowVersion。",
                RequiredPermission: "forms.instance.save",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.Workflow
            });

        services.AddCapability<GetFormInstanceInput, FormInstanceDetail?, GetFormInstanceHandler>(
            new CapabilityDescriptor(
                "form.instance.get",
                "获取表单草稿",
                "获取当前用户拥有的租户表单草稿。",
                RequiredPermission: "forms.instance.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.Workflow
            });

        services.AddCapability<ListFormInstancesInput, FormInstanceListResult, ListFormInstancesHandler>(
            new CapabilityDescriptor(
                "form.instance.list",
                "查询表单草稿",
                "分页查询当前用户拥有的未提交租户表单草稿。",
                RequiredPermission: "forms.instance.view",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Query,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.Workflow
            });

        services.AddCapability<CancelFormInstanceInput, bool, CancelFormInstanceHandler>(
            new CapabilityDescriptor(
                "form.instance.cancel",
                "取消表单草稿",
                "取消当前用户拥有且尚未提交的表单草稿。",
                RequiredPermission: "forms.instance.cancel",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Agent | CapabilityExposure.Workflow
            });

        services.AddCapability<CompleteFormInstanceInput, bool, CompleteFormInstanceHandler>(
            new CapabilityDescriptor(
                "form.instance.complete",
                "完成表单草稿",
                "将当前用户的草稿标记为已提交，并关联已创建的业务记录。",
                RequiredPermission: "forms.instance.save",
                RiskLevel: CapabilityRiskLevel.Low)
            {
                Kind = CapabilityKind.Command,
                Exposure = CapabilityExposure.UI | CapabilityExposure.Workflow
            });
    }

    public ValueTask InitializeAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
