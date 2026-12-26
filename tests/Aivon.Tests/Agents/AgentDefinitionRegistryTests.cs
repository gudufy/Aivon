using Aivon.Agents;
using Aivon.Agents.Runtime;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentDefinitionRegistryTests
{
    [Fact]
    public void Registry_resolves_agent_ids_case_insensitively_and_versions_exactly()
    {
        var v1 = Definition("crm-assistant", "1.0");
        var v2 = Definition("crm-assistant", "2.0");
        var registry = new AgentDefinitionRegistry([v1, v2]);

        Assert.Same(v2, registry.Get("CRM-ASSISTANT"));
        Assert.Same(v1, registry.GetVersion("CRM-ASSISTANT", "1.0"));
        Assert.Same(v2, registry.GetVersion("crm-assistant", "2.0"));
        Assert.Null(registry.GetVersion("crm-assistant", "2.1"));
    }

    [Fact]
    public void Registry_returns_one_latest_definition_per_agent()
    {
        var first = Definition("sales-assistant", "1.0");
        var second = Definition("sales-assistant", "2.0");
        var other = Definition("support-assistant", "1.0");
        var registry = new AgentDefinitionRegistry([first, second, other]);

        var all = registry.GetAll();

        Assert.Equal(2, all.Count);
        Assert.Contains(second, all);
        Assert.Contains(other, all);
        Assert.DoesNotContain(first, all);
    }

    [Fact]
    public void Execution_policy_keeps_context_window_opt_in_and_per_agent()
    {
        var defaults = new AgentExecutionPolicy();
        var configured = new AgentExecutionPolicy(MaxContextWindowTokens: 32768);

        Assert.Null(defaults.MaxContextWindowTokens);
        Assert.Equal(32768, configured.MaxContextWindowTokens);
    }

    private static AgentDefinition Definition(string id, string version) =>
        new(
            id,
            id,
            "Test agent",
            version,
            "default",
            "You are a test agent.",
            Array.Empty<AgentCapabilityBinding>(),
            new AgentExecutionPolicy());
}
