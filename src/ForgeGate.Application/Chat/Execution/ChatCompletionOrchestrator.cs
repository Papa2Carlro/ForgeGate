using ForgeGate.Application.AgentGuard;
using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Activity;
using ForgeGate.Application.Chat.Correction;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Routing.Resolution;
using ForgeGate.Domain.AgentGuard;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Chat.Execution;

/// <summary>
/// Application use-case coordinator for chat completion with transparent route failover.
/// 
/// This orchestrator:
/// 1. Resolves an initial route
/// 2. Executes the request against that route via ChatExecutionService
/// 3. If tool calls are present in the response, evaluates them through Agent Guard
/// 4. If the execution fails with RetryViaAnotherRoute, excludes the failed route
///    and attempts to resolve an alternative route in the SAME quality tier
/// 5. Repeats until success or no more alternatives
/// 
/// Exhaustion contract:
/// - Initial resolution failure -> returns resolution failure directly
/// - All routes in locked tier exhausted -> returns NoEligibleRoute resolution failure
/// - Last provider failure is NOT returned after full exhaustion
/// - Terminal non-retryable provider failure -> returned immediately without failover
/// 
/// It does NOT:
/// - Perform quality tier downgrade
/// - Retrial the same route
/// - Wait/backoff between attempts
/// - Cross logical model fallback
/// - Stream handling
/// 
/// See: Docs/decisions/agent-guard-capability-translation.md
/// </summary>
public sealed class ChatCompletionOrchestrator : IChatCompletionOrchestrator
{
    private readonly IRouteResolver _routeResolver;
    private readonly ChatExecutionService _chatExecutionService;
    private readonly IAgentGuard? _agentGuard;
    private readonly CorrectionBudget _correctionBudget;
    private readonly IChatActivityRecorder _activity;

    /// <param name="correctionBudget">
    /// Finite correction budget after a policy Deny. Defaults to
    /// <see cref="CorrectionBudget.Disabled"/> (opt-in; Deny is returned immediately).
    /// </param>
    public ChatCompletionOrchestrator(
        IRouteResolver routeResolver,
        ChatExecutionService chatExecutionService,
        IAgentGuard? agentGuard = null,
        CorrectionBudget? correctionBudget = null,
        IChatActivityRecorder? activityRecorder = null)
    {
        _activity = activityRecorder ?? NullChatActivityRecorder.Instance;
        _routeResolver = routeResolver ?? throw new ArgumentNullException(nameof(routeResolver));
        _chatExecutionService = chatExecutionService ?? throw new ArgumentNullException(nameof(chatExecutionService));
        _agentGuard = agentGuard;
        _correctionBudget = correctionBudget ?? CorrectionBudget.Disabled;
    }

    public async Task<ChatCompletionOutcome> ExecuteAsync(
        CanonicalChatRequest request,
        CancellationToken cancellationToken)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));

        var attemptedRoutes = new HashSet<ModelRouteId>();
        DeclaredQualityTier? lockedTier = null;
        ProviderExecutionOutcome? lastFailure = null;

        while (true)
        {
            // Create or reuse context with exclusions and locked tier
            var context = lockedTier.HasValue
                ? new RouteResolutionContext(request, attemptedRoutes.ToHashSet(), lockedTier)
                : RouteResolutionContext.CreateFresh(request);

            // Resolve route
            var resolution = await _routeResolver.ResolveAsync(context, cancellationToken);

            if (!resolution.IsSuccess)
            {
                // No more routes available
                return ChatCompletionOutcome.FailWithResolutionError(resolution.FailureValue!);
            }

            var route = resolution.Route!;

            // Check if we've already attempted this route (safety check)
            if (attemptedRoutes.Contains(route.ModelRouteId))
            {
                return lastFailure != null
                    ? ChatCompletionOutcome.Failure(lastFailure.FailureValue!)
                    : ChatCompletionOutcome.FailWithResolutionError(
                        RouteResolutionFailure.NoEligibleRoute(request.RequestedModel!));
            }

            // Lock the quality tier on first successful resolution
            if (!lockedTier.HasValue)
            {
                lockedTier = route.QualityTier;
            }
            else if (route.QualityTier != lockedTier.Value)
            {
                // This should not happen due to resolver enforcing tier lock
            }

            // Execute against the resolved route
            attemptedRoutes.Add(route.ModelRouteId);

            try
            {
                var outcome = await _chatExecutionService.ExecuteAsync(request, route, cancellationToken);

                if (outcome.IsSuccess)
                {
                    // Evaluate tool calls through Agent Guard if present,
                    // with a bounded correction loop after policy Deny.
                    var guarded = await EvaluateWithCorrectionAsync(
                        request, route, outcome, cancellationToken);
                    if (guarded.Outcome != null)
                    {
                        return guarded.Outcome;
                    }

                    return ChatCompletionOutcome.Success(guarded.Response!, route);
                }

                // Execution failed - check if we should failover
                lastFailure = outcome;
                var failure = outcome.FailureValue;

                if (failure == null)
                {
                    // Should not happen, but treat as terminal
                    return ChatCompletionOutcome.Failure(new ProviderFailure
                    {
                        Category = ProviderFailureCategory.UnknownProviderFailure,
                        Retryability = ProviderFailureRetryability.NotRetryable,
                        Scope = ProviderFailureScope.ModelRoute,
                        SanitizedUpstreamMessage = "Unknown execution failure"
                    });
                }

                if (failure.Retryability != ProviderFailureRetryability.RetryViaAnotherRoute)
                {
                    // Terminal failure - do not failover
                    return ChatCompletionOutcome.Failure(failure);
                }

                // Continue to next attempt - the resolver will exclude this route
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                throw;
            }
        }
    }

    private readonly record struct GuardedResponse(
        CanonicalChatResponse? Response,
        ChatCompletionOutcome? Outcome);

    private sealed record ToolCallEvaluation(
        ChatCompletionOutcome? Outcome,
        AgentGuardResult? Denied,
        ToolCallInvocation? DeniedToolCall);

    /// <summary>
    /// Evaluates tool calls and, after a policy Deny, runs the bounded correction loop:
    /// feedback to the same model on the same route, then full Agent Guard re-evaluation.
    /// With the default (disabled) budget this behaves exactly as a single evaluation.
    /// </summary>
    private async Task<GuardedResponse> EvaluateWithCorrectionAsync(
        CanonicalChatRequest request,
        ModelRoute route,
        ProviderExecutionOutcome initial,
        CancellationToken cancellationToken)
    {
        var tracker = new CorrectionLoopTracker(_correctionBudget);
        var currentRequest = request;
        var response = initial.Response;

        while (true)
        {
            var evaluation = response != null
                ? await EvaluateToolCallsAsync(response.ToolCalls, route, cancellationToken)
                : new ToolCallEvaluation(null, null, null);

            if (evaluation.Outcome == null)
            {
                return new GuardedResponse(response, null);
            }

            if (evaluation.Denied == null
                || evaluation.DeniedToolCall == null
                || response == null
                || !tracker.Next(evaluation.Denied).ShouldCorrect)
            {
                return new GuardedResponse(null, evaluation.Outcome);
            }

            var feedback = CorrectionFeedback.TryBuild(evaluation.Denied, evaluation.DeniedToolCall);
            if (feedback == null)
            {
                // Malformed correction input (e.g. no denial reason): original Deny stands.
                return new GuardedResponse(null, evaluation.Outcome);
            }

            currentRequest = CorrectionFeedback.AppendCorrectionTurn(
                currentRequest, response.Content, evaluation.DeniedToolCall, feedback);

            var next = await _chatExecutionService.ExecuteAsync(currentRequest, route, cancellationToken);
            if (!next.IsSuccess)
            {
                var failure = next.FailureValue;
                return new GuardedResponse(
                    null,
                    ChatCompletionOutcome.Failure(failure ?? new ProviderFailure
                    {
                        Category = ProviderFailureCategory.UnknownProviderFailure,
                        Retryability = ProviderFailureRetryability.NotRetryable,
                        Scope = ProviderFailureScope.ModelRoute,
                        SanitizedUpstreamMessage = "Unknown execution failure"
                    }));
            }

            response = next.Response;
        }
    }

    private async Task<ToolCallEvaluation> EvaluateToolCallsAsync(
        IReadOnlyList<ToolCallInvocation> toolCalls,
        ModelRoute route,
        CancellationToken cancellationToken)
    {
        if (_agentGuard == null || toolCalls.Count == 0)
            return new ToolCallEvaluation(null, null, null);

        foreach (var toolCall in toolCalls)
        {
            var action = new AgentAction
            {
                Source = "tool_call",
                RawAction = $"{toolCall.Name} {toolCall.Arguments ?? string.Empty}".Trim(),
                Payload = toolCall.Arguments
            };

            var guardResult = _agentGuard.Evaluate(action);
            await _activity.RecordAsync(ChatActivityFactory.GuardDecision(route, guardResult), cancellationToken);

            if (!guardResult.IsSuccess)
            {
                return new ToolCallEvaluation(
                    ChatCompletionOutcome.Failure(new ProviderFailure
                    {
                        Category = ProviderFailureCategory.AgentGuardDenied,
                        Retryability = ProviderFailureRetryability.NotRetryable,
                        Scope = ProviderFailureScope.Request,
                        SanitizedUpstreamMessage = $"Agent Guard pipeline failed: {guardResult.FailureStage} - {guardResult.FailureReason}"
                    }),
                    null,
                    null);
            }

            switch (guardResult.Decision)
            {
                case PolicyDecision.Allow:
                    continue; // All tool calls allowed, proceed
                case PolicyDecision.Deny:
                    return new ToolCallEvaluation(
                        ChatCompletionOutcome.Failure(new ProviderFailure
                        {
                            Category = ProviderFailureCategory.AgentGuardDenied,
                            Retryability = ProviderFailureRetryability.NotRetryable,
                            Scope = ProviderFailureScope.Request,
                            SanitizedUpstreamMessage = $"Agent Guard: tool call '{toolCall.Name}' denied by policy",
                            PolicyDecision = PolicyDecision.Deny
                        }),
                        guardResult,
                        toolCall);
                case PolicyDecision.RequireHumanApproval:
                    return new ToolCallEvaluation(
                        ChatCompletionOutcome.Failure(new ProviderFailure
                        {
                            Category = ProviderFailureCategory.AgentGuardDenied,
                            Retryability = ProviderFailureRetryability.NotRetryable,
                            Scope = ProviderFailureScope.Request,
                            SanitizedUpstreamMessage = $"Agent Guard: tool call '{toolCall.Name}' requires human approval",
                            PolicyDecision = PolicyDecision.RequireHumanApproval
                        }),
                        null,
                        null);
            }
        }

        return new ToolCallEvaluation(null, null, null);
    }
}
