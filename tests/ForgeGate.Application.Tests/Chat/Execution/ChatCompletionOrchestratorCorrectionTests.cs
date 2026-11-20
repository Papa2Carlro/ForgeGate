using ForgeGate.Application.AgentGuard;
using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Correction;
using ForgeGate.Application.Chat.Execution;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Routing.Eligibility;
using ForgeGate.Application.Chat.Routing.Health;
using ForgeGate.Application.Tests.Chat.TestDoubles;
using ForgeGate.Domain.AgentGuard;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Routing;
using Microsoft.Extensions.Options;

namespace ForgeGate.Application.Tests.Chat.Execution;

public class ChatCompletionOrchestratorCorrectionTests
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

    private sealed class CapturingProvider : IChatCompletionProvider
    {
        public List<CanonicalChatRequest> Requests { get; } = new();

        public Task<ProviderExecutionOutcome> ExecuteAsync(
            ModelRoute route, CanonicalChatRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(ProviderExecutionOutcome.Success(new CanonicalChatResponse
            {
                Content = "",
                ToolCalls = new[]
                {
                    new ToolCallInvocation
                    {
                        Id = $"call_{Requests.Count}",
                        Name = "file_read",
                        Arguments = "{\"path\":\"/secret\"}"
                    }
                }
            }));
        }
    }

    private static AgentGuardResult Deny(string? reason = "path is outside workspace") =>
        AgentGuardResult.Success(PolicyDecision.Deny, ActionIntentKind.FileRead, "/secret", reason: reason);

    private static AgentGuardResult Allow() =>
        AgentGuardResult.Success(PolicyDecision.Allow, ActionIntentKind.FileRead, "/workspace/a");

    private static AgentGuardResult Human() =>
        AgentGuardResult.Success(PolicyDecision.RequireHumanApproval, ActionIntentKind.FileDelete, "/workspace/a");

    private static (ChatCompletionOrchestrator, CapturingProvider) Setup(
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
        var provider = new CapturingProvider();
        var executionService = new ChatExecutionService(
            new FakeProviderResolver(provider, new FakeStreamingChatCompletionProvider()),
            new RouteHealthFeedback(health));
        return (new ChatCompletionOrchestrator(resolver, executionService, guard, budget), provider);
    }

    [Fact]
    public async Task DefaultBudget_Disabled_DenyReturnedImmediately()
    {
        var guard = new ScriptedGuard(Deny());
        var (orchestrator, provider) = Setup(guard, budget: null);

        var outcome = await orchestrator.ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.Deny, outcome.FailureValue!.PolicyDecision);
        Assert.Single(provider.Requests);
        Assert.Equal(1, guard.Calls);
    }

    [Fact]
    public async Task DenyThenAllow_CorrectsOnce_AndSucceeds()
    {
        var guard = new ScriptedGuard(Deny(), Allow());
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.True(outcome.IsSuccess);
        Assert.Equal(2, provider.Requests.Count);
        Assert.Equal(2, guard.Calls);

        var corrected = provider.Requests[1];
        Assert.Equal(3, corrected.Messages.Count);
        Assert.Equal("assistant", corrected.Messages[1].Role);
        Assert.Equal("user", corrected.Messages[2].Role);
        Assert.Contains("decision: Deny", corrected.Messages[2].Content);
        Assert.Contains("reason: path is outside workspace", corrected.Messages[2].Content);
        Assert.Contains("capability: FileRead", corrected.Messages[2].Content);
    }

    [Fact]
    public async Task RepeatedDeny_StopsAtBudget_AndReturnsDeny()
    {
        var guard = new ScriptedGuard(Deny());
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(2));

        var outcome = await orchestrator.ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.Deny, outcome.FailureValue!.PolicyDecision);
        Assert.Equal(3, provider.Requests.Count); // initial + 2 corrections
        Assert.Equal(3, guard.Calls);
    }

    [Fact]
    public async Task RequireHumanApproval_IsNotCorrected()
    {
        var guard = new ScriptedGuard(Human());
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.RequireHumanApproval, outcome.FailureValue!.PolicyDecision);
        Assert.Single(provider.Requests);
    }

    [Fact]
    public async Task DenyWithoutReason_IsNotCorrected()
    {
        var guard = new ScriptedGuard(Deny(reason: null));
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Equal(PolicyDecision.Deny, outcome.FailureValue!.PolicyDecision);
        Assert.Single(provider.Requests);
    }

    [Fact]
    public async Task PipelineFailure_IsNotCorrected()
    {
        var guard = new ScriptedGuard(AgentGuardResult.NormalizationFailed("raw", "bad"));
        var (orchestrator, provider) = Setup(guard, new CorrectionBudget(3));

        var outcome = await orchestrator.ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.False(outcome.IsSuccess);
        Assert.Single(provider.Requests);
    }

    [Fact]
    public void Feedback_ExcludesLayer3AndMetadata()
    {
        var denied = AgentGuardResult.Success(
            PolicyDecision.Deny, ActionIntentKind.FileRead, "/secret",
            metadata: "internal-bag", reason: "nope");

        var text = CorrectionFeedback.TryBuild(
            denied, new ToolCallInvocation { Id = "1", Name = "file_read", Arguments = "{}" });

        Assert.NotNull(text);
        Assert.DoesNotContain("internal-bag", text);
    }
}
