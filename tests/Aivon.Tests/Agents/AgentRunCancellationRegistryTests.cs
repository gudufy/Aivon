using Aivon.Agents.Runtime;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class AgentRunCancellationRegistryTests
{
    [Fact]
    public void Cancel_signals_registered_run_and_registration_removes_it()
    {
        var registry = new AgentRunCancellationRegistry();
        var runId = Guid.CreateVersion7();
        using (var registration = registry.Register(runId))
        {
            Assert.False(registration.Token.IsCancellationRequested);
            Assert.True(registry.Cancel(runId));
            Assert.True(registration.Token.IsCancellationRequested);
        }

        Assert.False(registry.Cancel(runId));
    }

    [Fact]
    public void Duplicate_active_run_registration_is_rejected()
    {
        var registry = new AgentRunCancellationRegistry();
        var runId = Guid.CreateVersion7();
        using var registration = registry.Register(runId);

        Assert.Throws<InvalidOperationException>(() => registry.Register(runId));
    }
}
