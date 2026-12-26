using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Aivon.Agents;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Compaction;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Aivon.Agents.Runtime;

public sealed class MafAgentRuntime(
    IAgentRegistry agentRegistry,
    IAgentModelClientResolver modelClientResolver,
    AgentCapabilityToolFactory capabilityToolFactory,
    ILoggerFactory loggerFactory,
    IServiceProvider services,
    AgentRunExecutionSignals? executionSignals = null) : IAgentRuntime
{
    public async IAsyncEnumerable<AgentRuntimeEvent> RunStreamingAsync(
        AgentRunRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var definition = agentRegistry.GetVersion(request.AgentId, request.AgentVersion)
            ?? throw new InvalidOperationException(
                $"Agent '{request.AgentId}' version '{request.AgentVersion}' is not registered.");
        if (!definition.IsEnabled)
            throw new InvalidOperationException($"Agent '{definition.Id}' is disabled.");

        var innerChatClient = modelClientResolver.GetClient(definition.ModelKey)
            ?? throw new InvalidOperationException(
                $"No IChatClient is registered for agent model key '{definition.ModelKey}'.");
        var budget = new AgentExecutionBudget(definition.ExecutionPolicy);
        var chatClient = new BudgetedChatClient(innerChatClient, budget, executionSignals);
        IChatClient agentChatClient = chatClient;
        if (definition.ExecutionPolicy.MaxContextWindowTokens is int maxContextWindowTokens)
        {
            if (maxContextWindowTokens <= definition.ExecutionPolicy.MaxOutputTokens)
                throw new InvalidOperationException(
                    "The configured Agent context window must exceed its maximum output token budget.");

#pragma warning disable MAAI001 // MAF context compaction is experimental; kept opt-in per Agent definition.
            var compaction = new CompactionProvider(
                new ContextWindowCompactionStrategy(
                    maxContextWindowTokens: maxContextWindowTokens,
                    maxOutputTokens: definition.ExecutionPolicy.MaxOutputTokens),
                loggerFactory: loggerFactory);
            agentChatClient = chatClient.AsBuilder()
                .UseAIContextProviders(compaction)
                .Build();
#pragma warning restore MAAI001
        }

        var tools = capabilityToolFactory.CreateTools(definition, request, budget).ToList();
        var agent = new ChatClientAgent(
            agentChatClient,
            definition.Instructions,
            definition.Id,
            definition.Description,
            tools: tools,
            loggerFactory: loggerFactory,
            services: services);

        AgentSession session;
        if (string.IsNullOrWhiteSpace(request.SessionStateJson))
        {
            session = await agent.CreateSessionAsync(cancellationToken);
        }
        else
        {
            using var state = JsonDocument.Parse(request.SessionStateJson);
            session = await agent.DeserializeSessionAsync(
                state.RootElement, cancellationToken: cancellationToken);
        }

        yield return new AgentRuntimeEvent(AgentRuntimeEventType.RunStarted);

        var text = new StringBuilder();
        var messages = new[] { new ChatMessage(ChatRole.User, request.UserMessage) };
        var runOptions = new ChatClientAgentRunOptions(new ChatOptions
        {
            MaxOutputTokens = definition.ExecutionPolicy.MaxOutputTokens
        });

        await foreach (var update in agent.RunStreamingAsync(
            messages, session, runOptions, cancellationToken))
        {
            if (string.IsNullOrEmpty(update.Text))
                continue;

            text.Append(update.Text);
            yield return new AgentRuntimeEvent(AgentRuntimeEventType.TextDelta, Text: update.Text);
        }

        var serializedSession = await agent.SerializeSessionAsync(
            session, cancellationToken: cancellationToken);
        var finalText = text.ToString();
        yield return new AgentRuntimeEvent(AgentRuntimeEventType.MessageCompleted, Text: finalText);
        if (executionSignals?.PendingApprovalId is Guid approvalId)
        {
            yield return new AgentRuntimeEvent(
                AgentRuntimeEventType.RunWaitingForApproval,
                Text: executionSignals.PendingApprovalPrompt ??
                      $"Approval {approvalId:D} is required before this AgentRun can continue.",
                SessionStateJson: serializedSession.GetRawText());
            yield break;
        }

        yield return new AgentRuntimeEvent(
            AgentRuntimeEventType.RunCompleted,
            SessionStateJson: serializedSession.GetRawText());
    }
}
