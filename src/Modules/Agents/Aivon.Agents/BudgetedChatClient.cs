using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace Aivon.Agents.Runtime;

public sealed class BudgetedChatClient(
    IChatClient innerClient,
    AgentExecutionBudget budget) : DelegatingChatClient(innerClient)
{
    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        budget.ConsumeModelCall();
        return base.GetResponseAsync(messages, options, cancellationToken);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        budget.ConsumeModelCall();
        await foreach (var update in base.GetStreamingResponseAsync(
                           messages, options, cancellationToken).WithCancellation(cancellationToken))
            yield return update;
    }

    protected override void Dispose(bool disposing)
    {
        // The underlying chat client is owned by DI, not by an individual Agent run.
    }
}
