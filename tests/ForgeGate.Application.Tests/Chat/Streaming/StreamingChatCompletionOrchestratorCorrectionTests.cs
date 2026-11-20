using ForgeGate.Application.AgentGuard;
using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Correction;
using ForgeGate.Application.Chat.Execution;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Routing.Eligibility;
using ForgeGate.Application.Chat.Routing.Health;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Application.Tests.Chat.Execution;
using ForgeGate.Application.Tests.Chat.TestDoubles;
using ForgeGate.Domain.AgentGuard;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Routing;
using Microsoft.Extensions.Options;

namespace ForgeGate.Application.Tests.Chat.Streaming;

public class StreamingChatCompletionOrchestratorCorrectionTests
{
    private sealed class ScriptedGuard : IAgentGuard
    {
        private readonly Queue<AgentGuardResult> _results;
        public int Calls { get; private set; }

        public ScriptedGuard(params AgentGuardResult[] results) => _results = new(results);

        public AgentGuardResult Evaluate(AgentAction action)
        {
            Calls++;
            return _results.Count > 1 ? _results.Dequeue() : _results.Peek();
        }
    }

    private sealed class CountingStreamingProvider : IStreamingChatCompletionProvider
    {
        public List<StreamingChatRequest> Requests { get; } = new();

        public Task<StreamingExecutionOutcome> ExecuteStreamingAsync(
            ModelRoute route,
            StreamingChatRequest request,
            StreamingBuffer buffer,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            var chunk = $"chunk-{Requests.Count}";
            buffer.TryAddChunk(chunk);
            buffer.Commit();
            return Task.FromResult(StreamingExecutionOutcome.Success(
                new[] { chunk },
                true,
                route,
                new[]
                {
                    new ToolCallInvocation { Id = "1", Index = 0, Name = "read_file", Arguments = "{\"path\":\"/secret\"}" }
                }));
        }
    }

    private static AgentGuardResult Deny(string? reason = "path is outside workspace") =>
        AgentGuardResult.Success(PolicyDecision.Deny, ActionIntentKind.FileRead, "/secret", reason: reason);

    private static AgentGuardResult Allow() =>
        AgentGuardResult.Success(PolicyDecision.Allow, ActionIntentKind.FileRead, "/workspace/a");

    private static AgentGuardResult Human() =>
        AgentGuardResult.Success(PolicyDecision.RequireHumanApproval, ActionIntentKind.FileDelete, "/workspace/a");

    private static (StreamingChatCompletionOrchestrator, CountingStreamingProvider) Setup(
        IAgentGuard guard, CorrectionBudget? budget)
    {
        var health = new InMemoryRouteHealthStateProvider();
        var config = OrchestratorTestHelpers.MakeConfig(
            ("gpt-4", "gpt-4-turbo", DeclaredQualityTier.Preferred, 100));
        var resolver = new ConfiguredRouteResolver(
            Options.Create(config),
            new HardRouteEligibilityEvaluator(),
            new RouteHealthRanker(health),
            new InMemoryRouteCapacityCoordinator());
        var provider = new CountingStreamingProvider();
        var executionService = new ChatExecutionService(
            new FakeProviderResolver(new FakeChatCompletionProvider(), provider),
            new RouteHealthFeedback(health));
        return (new StreamingChatCompletionOrchestrator(resolver, executionService, guard, budget), provider);
    }

    private static StreamingChatRequest MakeRequest() =>
        new() { BaseRequest = OrchestratorTestHelpers.MakeRequest(), Stream = true };

    [Fact]
    public async Task DefaultBudget_Disabled_DenyReturnedImmediately()
    {
        var guard = new ScriptedGuard(Deny());
        var (orchestrator, provider) = Setup(guard, budget: null);

        var outcome = await orchestrator.ExecuteStreamingAsync(MakeRequest(), new StreamingBuffer(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.Deny, outcome.FailureValue!.PolicyDecision);
        Assert.Single(provider.Requests);
        Assert.Equal(1, guard.Calls);
    }

    [Fact]
    public async Task DenyThenAllow_CorrectsOnce_ReturnsOnlyFinalChunks()
    {
        var guard = new ScriptedGuard(Deny(), Allow());
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));
        var buffer = new StreamingBuffer();

        var outcome = await orchestrator.ExecuteStreamingAsync(MakeRequest(), buffer, default);

        Assert.True(outcome.IsSuccess);
        Assert.Equal(2, provider.Requests.Count);
        Assert.Equal(2, guard.Calls);

        // The denied attempt's chunk must not leak to the client.
        Assert.Equal(new[] { "chunk-2" }, outcome.BufferedChunks);
        Assert.True(outcome.IsCommitted);

        var corrected = provider.Requests[1].BaseRequest;
        Assert.Equal(3, corrected.Messages.Count);
        Assert.Equal("assistant", corrected.Messages[1].Role);
        Assert.Equal("user", corrected.Messages[2].Role);
        Assert.Contains("decision: Deny", corrected.Messages[2].Content);
        Assert.Contains("reason: path is outside workspace", corrected.Messages[2].Content);
        Assert.True(provider.Requests[1].Stream);
    }

    [Fact]
    public async Task RepeatedDeny_StopsAtBudget_AndReturnsDeny()
    {
        var guard = new ScriptedGuard(Deny());
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(2));

        var outcome = await orchestrator.ExecuteStreamingAsync(MakeRequest(), new StreamingBuffer(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.Deny, outcome.FailureValue!.PolicyDecision);
        Assert.Equal(3, provider.Requests.Count);
        Assert.Equal(3, guard.Calls);
    }

    [Fact]
    public async Task RequireHumanApproval_IsNotCorrected()
    {
        var guard = new ScriptedGuard(Human());
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteStreamingAsync(MakeRequest(), new StreamingBuffer(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.RequireHumanApproval, outcome.FailureValue!.PolicyDecision);
        Assert.Single(provider.Requests);
    }

    [Fact]
    public async Task DenyWithoutReason_IsNotCorrected()
    {
        var guard = new ScriptedGuard(Deny(reason: null));
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteStreamingAsync(MakeRequest(), new StreamingBuffer(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Single(provider.Requests);
    }

    [Fact]
    public async Task PipelineFailure_IsNotCorrected()
    {
        var guard = new ScriptedGuard(AgentGuardResult.TranslationFailed("cap", "bad"));
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteStreamingAsync(MakeRequest(), new StreamingBuffer(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Single(provider.Requests);
    }
}
