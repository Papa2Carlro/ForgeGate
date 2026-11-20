using ForgeGate.Application.AgentGuard;
using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Activity;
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

public class ChatActivityRecordingTests
{
    private sealed class ListRecorder : IChatActivityRecorder
    {
        public List<ChatActivity> Items { get; } = new();
        public Task RecordAsync(ChatActivity activity, CancellationToken cancellationToken = default)
        {
            Items.Add(activity);
            return Task.CompletedTask;
        }
    }

    private sealed class ScriptedGuard(params AgentGuardResult[] results) : IAgentGuard
    {
        private readonly Queue<AgentGuardResult> _results = new(results);
        public AgentGuardResult Evaluate(AgentAction action)
            => _results.Count > 1 ? _results.Dequeue() : _results.Peek();
    }

    private sealed class ToolCallProvider : IChatCompletionProvider
    {
        public Task<ProviderExecutionOutcome> ExecuteAsync(
            ModelRoute route, CanonicalChatRequest request, CancellationToken cancellationToken)
            => Task.FromResult(ProviderExecutionOutcome.Success(new CanonicalChatResponse
            {
                Content = "",
                ToolCalls = new[]
                {
                    new ToolCallInvocation { Id = "c1", Name = "file_read", Arguments = "{\"path\":\"/top-secret\"}" }
                }
            }));
    }

    private static ChatCompletionOrchestrator Setup(IAgentGuard guard, ListRecorder recorder, CorrectionBudget? budget = null)
    {
        var health = new InMemoryRouteHealthStateProvider();
        var config = OrchestratorTestHelpers.MakeConfig(
            ("gpt-4", "gpt-4-turbo", DeclaredQualityTier.Preferred, 100));
        var resolver = new ConfiguredRouteResolver(
            Options.Create(config),
            new HardRouteEligibilityEvaluator(),
            new RouteHealthRanker(health),
            new InMemoryRouteCapacityCoordinator());
        var execution = new ChatExecutionService(
            new FakeProviderResolver(new ToolCallProvider(), new FakeStreamingChatCompletionProvider()),
            new RouteHealthFeedback(health),
            capacityCoordinator: null,
            activityRecorder: recorder);
        return new ChatCompletionOrchestrator(resolver, execution, guard, budget, recorder);
    }

    [Fact]
    public async Task Deny_RecordsProviderAttemptAndGuardDecision_WithoutSensitiveData()
    {
        var recorder = new ListRecorder();
        var guard = new ScriptedGuard(AgentGuardResult.Success(
            PolicyDecision.Deny, ActionIntentKind.FileRead, "/top-secret", reason: "outside workspace"));

        await Setup(guard, recorder).ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.Equal(2, recorder.Items.Count);

        var attempt = recorder.Items[0];
        Assert.Equal(ActivityType.ChatProviderAttempt, attempt.Type);
        Assert.True(attempt.Success);
        Assert.Contains("logical=gpt-4", attempt.Detail);

        var decision = recorder.Items[1];
        Assert.Equal(ActivityType.AgentGuardDecision, decision.Type);
        Assert.False(decision.Success);
        Assert.Equal("decision=Deny;capability=FileRead", decision.Detail);

        Assert.All(recorder.Items, i =>
        {
            Assert.DoesNotContain("top-secret", i.Detail);
            Assert.DoesNotContain("outside workspace", i.Detail);
        });
    }

    [Fact]
    public async Task Allow_RecordsGuardDecisionAsSuccess()
    {
        var recorder = new ListRecorder();
        var guard = new ScriptedGuard(AgentGuardResult.Success(
            PolicyDecision.Allow, ActionIntentKind.FileRead, "/workspace/a"));

        await Setup(guard, recorder).ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.Contains(recorder.Items, i => i.Type == ActivityType.AgentGuardDecision && i.Success);
    }

    [Fact]
    public async Task CorrectionLoop_RecordsEachAttemptAndDecision()
    {
        var recorder = new ListRecorder();
        var guard = new ScriptedGuard(
            AgentGuardResult.Success(PolicyDecision.Deny, ActionIntentKind.FileRead, "/x", reason: "no"),
            AgentGuardResult.Success(PolicyDecision.Allow, ActionIntentKind.FileRead, "/y"));

        await Setup(guard, recorder, new CorrectionBudget(3)).ExecuteAsync(OrchestratorTestHelpers.MakeRequest(), default);

        Assert.Equal(2, recorder.Items.Count(i => i.Type == ActivityType.ChatProviderAttempt));
        Assert.Equal(2, recorder.Items.Count(i => i.Type == ActivityType.AgentGuardDecision));
    }
}
