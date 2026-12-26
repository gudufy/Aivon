using System.Collections.Concurrent;

namespace Aivon.Agents.Runtime;

public sealed class AgentRunCancellationRegistry
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _activeRuns = new();

    public AgentRunCancellationRegistration Register(Guid runId)
    {
        if (runId == Guid.Empty)
            throw new ArgumentException("Agent run ID cannot be empty.", nameof(runId));

        var source = new CancellationTokenSource();
        if (!_activeRuns.TryAdd(runId, source))
        {
            source.Dispose();
            throw new InvalidOperationException($"Agent run '{runId}' is already active in this process.");
        }

        return new AgentRunCancellationRegistration(this, runId, source);
    }

    public bool Cancel(Guid runId)
    {
        if (!_activeRuns.TryGetValue(runId, out var source))
            return false;

        try
        {
            source.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    internal void Unregister(Guid runId, CancellationTokenSource source)
    {
        if (_activeRuns.TryGetValue(runId, out var current) &&
            ReferenceEquals(current, source))
        {
            _activeRuns.TryRemove(runId, out _);
        }
        source.Dispose();
    }
}

public sealed class AgentRunCancellationRegistration(
    AgentRunCancellationRegistry owner,
    Guid runId,
    CancellationTokenSource source) : IDisposable
{
    public CancellationToken Token => source.Token;

    public void Dispose() => owner.Unregister(runId, source);
}
