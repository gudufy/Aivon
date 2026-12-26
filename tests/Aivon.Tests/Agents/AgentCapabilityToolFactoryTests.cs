using System.Text.Json;
using Aivon.Agents;
using Aivon.Agents.Runtime;
using Aivon.Capabilities;
using Microsoft.Extensions.AI;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentCapabilityToolFactoryTests
{
    [Fact]
    public void Factory_exposes_queries_and_only_low_risk_idempotent_commands()
    {
        var registrations = new[]
        {
            Registration("crm.customer.lookup", CapabilityKind.Query, requiresIdempotency: false),
            Registration("crm.order.create", CapabilityKind.Command, requiresIdempotency: true),
            Registration("crm.order.update", CapabilityKind.Command, requiresIdempotency: false),
            Registration("crm.payment.capture", CapabilityKind.Command, requiresIdempotency: true,
                risk: CapabilityRiskLevel.High),
            Registration("crm.order.approve", CapabilityKind.Command, requiresIdempotency: true,
                approval: ApprovalPolicyType.Always)
        };
        var registry = new CapabilityRegistry(registrations);
        var factory = new AgentCapabilityToolFactory(
            registry,
            null!,
            null!,
            null!,
            TimeProvider.System,
            new AgentRunExecutionSignals());
        var definition = new AgentDefinition(
            "crm-assistant",
            "CRM Assistant",
            "Test agent",
            "1.0",
            "default",
            "You are a test agent.",
            registrations.Select(x => new AgentCapabilityBinding(x.Descriptor.Id)).ToArray(),
            new AgentExecutionPolicy());
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        var request = new AgentRunRequest(
            tenantId,
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            definition.Id,
            definition.Version,
            "Create a safe order",
            null,
            new CapabilityExecutionContext(
                tenantId,
                new ActorContext(userId, null, "Test User", true),
                new CallerContext(CapabilityCallerType.UI),
                Guid.CreateVersion7()),
            "worker-test",
            1);

        var tools = factory.CreateTools(
            definition,
            request,
            new AgentExecutionBudget(definition.ExecutionPolicy));

        Assert.Equal(
            ["crm_customer_lookup", "crm_order_create", "crm_order_approve"],
            tools.Select(x => x.Name));
    }

    private static CapabilityRegistration Registration(
        string id,
        CapabilityKind kind,
        bool requiresIdempotency,
        CapabilityRiskLevel risk = CapabilityRiskLevel.Low,
        ApprovalPolicyType approval = ApprovalPolicyType.None)
    {
        var descriptor = new CapabilityDescriptor(
            id,
            id,
            "Test capability",
            RiskLevel: risk)
        {
            Kind = kind,
            Exposure = CapabilityExposure.Agent,
            RequiresIdempotencyKey = requiresIdempotency,
            ApprovalPolicy = approval
        };
        return new CapabilityRegistration(
            descriptor,
            typeof(JsonElement),
            typeof(string),
            typeof(object),
            static (_, _, _, _) => ValueTask.FromResult<object?>("ok"));
    }
}
