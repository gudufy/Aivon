using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace Aivon.Agents.Runtime;

public sealed class BudgetedChatClient(
    IChatClient innerClient,
    AgentExecutionBudget budget,
    AgentRunExecutionSignals? executionSignals = null) : DelegatingChatClient(innerClient)
{
    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        budget.ConsumeModelCall();
        return GetResponseAndRecordUsageAsync(messages, options, cancellationToken);
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        budget.ConsumeModelCall();
        await foreach (var update in base.GetStreamingResponseAsync(
                           messages, options, cancellationToken).WithCancellation(cancellationToken))
        {
            foreach (var usage in update.Contents.OfType<UsageContent>())
                executionSignals?.RecordModelUsage(update.ModelId, usage.Details);
            yield return update;
        }
    }

    private async Task<ChatResponse> GetResponseAndRecordUsageAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        CancellationToken cancellationToken)
    {
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        if (response.Usage is not null)
            executionSignals?.RecordModelUsage(response.ModelId, response.Usage);
        return response;
    }

    protected override void Dispose(bool disposing)
    {
        // The underlying chat client is owned by DI, not by an individual Agent run.
    }
}
