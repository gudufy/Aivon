using Aivon.Agents;
using System.Runtime.CompilerServices;
using Aivon.Agents;
using Aivon.Agents.Runtime;
using Microsoft.Extensions.AI;
using Xunit;

namespace Aivon.Tests.Agents;

public sealed class BudgetedChatClientTests
{
    [Fact]
    public async Task Captures_usage_from_streaming_and_non_streaming_model_responses()
    {
        var signals = new AgentRunExecutionSignals();
        var budget = new AgentExecutionBudget(new AgentExecutionPolicy());
        var client = new BudgetedChatClient(new UsageChatClient(), budget, signals);

        await client.GetResponseAsync([new ChatMessage(ChatRole.User, "non-streaming")]);
        await foreach (var _ in client.GetStreamingResponseAsync(
                           [new ChatMessage(ChatRole.User, "streaming")]))
        {
        }

        var usage = signals.DrainModelUsage();

        Assert.Equal(2, usage.Count);
        Assert.Equal("model-non-stream", usage[0].ProviderModelId);
        Assert.Equal(11, usage[0].InputTokenCount);
        Assert.Equal(7, usage[0].OutputTokenCount);
        Assert.Equal("model-stream", usage[1].ProviderModelId);
        Assert.Equal(13, usage[1].InputTokenCount);
        Assert.Equal(9, usage[1].OutputTokenCount);
    }

    private sealed class UsageChatClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new ChatResponse
            {
                ModelId = "model-non-stream",
                Usage = new UsageDetails
                {
                    InputTokenCount = 11,
                    OutputTokenCount = 7,
                    TotalTokenCount = 18
                }
            });

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return new ChatResponseUpdate
            {
                ModelId = "model-stream",
                Contents =
                [
                    new UsageContent(new UsageDetails
                    {
                        InputTokenCount = 13,
                        OutputTokenCount = 9,
                        TotalTokenCount = 22
                    })
                ]
            };
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
