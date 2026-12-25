namespace Aivon.Runtime;
public enum AivonHostState { Starting, Ready, Stopping, Failed }
public sealed class AivonRuntimeState
{
    private int _state = (int)AivonHostState.Starting;
    public AivonHostState State => (AivonHostState)Volatile.Read(ref _state);
    public bool IsReady => State == AivonHostState.Ready;
    internal void MarkReady() => Interlocked.Exchange(ref _state, (int)AivonHostState.Ready);
    internal void MarkStopping() => Interlocked.Exchange(ref _state, (int)AivonHostState.Stopping);
    internal void MarkFailed() => Interlocked.Exchange(ref _state, (int)AivonHostState.Failed);
}
