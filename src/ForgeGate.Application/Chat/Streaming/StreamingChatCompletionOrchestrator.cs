using ForgeGate.Application.AgentGuard;
using ForgeGate.Application.Chat.Activity;
using ForgeGate.Application.Chat.Correction;
using ForgeGate.Application.Chat.Execution;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Routing.Resolution;
using ForgeGate.Domain.AgentGuard;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Chat.Streaming;

/// <summary>
/// Application use-case coordinator for streaming chat completion with transparent route failover.
/// 
/// This orchestrator:
/// 1. Resolves an initial route (with tier locking)
/// 2. Executes streaming against that route via ChatExecutionService
/// 3. If tool calls are present in the accumulated result, evaluates them through Agent Guard
/// 4. If the execution fails with RetryViaAnotherRoute, excludes the failed route
///    and attempts to resolve an alternative route in the SAME quality tier
/// 5. After commit, no silent failover allowed
/// 
/// It does NOT:
/// - Perform quality tier downgrade
/// - Retrial the same route
/// - Wait/backoff between attempts
/// - Cross logical model fallback
/// </summary>
public sealed class StreamingChatCompletionOrchestrator : IStreamingChatCompletionOrchestrator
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
    public StreamingChatCompletionOrchestrator(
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

    public async Task<StreamingExecutionOutcome> ExecuteStreamingAsync(
        StreamingChatRequest request,
        StreamingBuffer buffer,
        CancellationToken cancellationToken)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));

        if (buffer == null)
            throw new ArgumentNullException(nameof(buffer));

        var attemptedRoutes = new HashSet<ModelRouteId>();
        DeclaredQualityTier? lockedTier = null;
        ProviderFailure? lastFailure = null;

        while (true)
        {
            // Create or reuse context with exclusions and locked tier
            var context = lockedTier.HasValue
                ? new RouteResolutionContext(request.BaseRequest, attemptedRoutes.ToHashSet(), lockedTier)
                : RouteResolutionContext.CreateFresh(request.BaseRequest);

            // Resolve route
            var resolution = await _routeResolver.ResolveAsync(context, cancellationToken);

            if (!resolution.IsSuccess)
            {
                // No more routes available
                return StreamingExecutionOutcome.Failure(
                    new ProviderFailure
                    {
                        Category = ProviderFailureCategory.UnknownProviderFailure,
                        Retryability = ProviderFailureRetryability.NotRetryable,
                        Scope = ProviderFailureScope.ModelRoute,
                        SanitizedUpstreamMessage = resolution.FailureValue!.Details ?? "No eligible route"
                    });
            }

            var resolvedRoute = resolution.Route!;

            // Check if we've already attempted this route (safety check)
            if (attemptedRoutes.Contains(resolvedRoute.ModelRouteId))
            {
                return lastFailure != null
                    ? StreamingExecutionOutcome.Failure(lastFailure)
                    : StreamingExecutionOutcome.Failure(
                        new ProviderFailure
                        {
                            Category = ProviderFailureCategory.UnknownProviderFailure,
                            Retryability = ProviderFailureRetryability.NotRetryable,
                            Scope = ProviderFailureScope.ModelRoute,
                            SanitizedUpstreamMessage = "No eligible route for requested model"
                        });
            }

            // Lock the quality tier on first successful resolution
            if (!lockedTier.HasValue)
            {
                lockedTier = resolvedRoute.QualityTier;
            }

            attemptedRoutes.Add(resolvedRoute.ModelRouteId);

            // Reset buffer for new attempt (clear pre-commit state)
            buffer.Clear();

            try
            {
                // Execute against the resolved route
                var outcome = await _chatExecutionService.ExecuteStreamingAsync(
                    request,
                    resolvedRoute,
                    buffer,
                    cancellationToken);

                if (outcome.IsSuccess)
                {
                    // Commit the buffer if we have content
                    if (buffer.GetBufferedChunks().Count > 0)
                    {
                        buffer.Commit();
                    }

                    // Evaluate tool calls through Agent Guard if present, with a bounded
                    // correction loop after policy Deny. Nothing has reached the client yet:
                    // chunks are only returned with the final Success outcome.
                    var toolCallOutcome = await EvaluateWithCorrectionAsync(
                        request, resolvedRoute, outcome, buffer, cancellationToken);
                    if (toolCallOutcome != null)
                    {
                        return toolCallOutcome;
                    }

                    return StreamingExecutionOutcome.Success(
                        buffer.GetBufferedChunks(),
                        buffer.IsCommitted,
                        resolvedRoute);
                }

                // Streaming failed - check if we should failover
                lastFailure = outcome.FailureValue;
                var failure = outcome.FailureValue;

                if (failure == null)
                {
                    return StreamingExecutionOutcome.Failure(
                        new ProviderFailure
                        {
                            Category = ProviderFailureCategory.UnknownProviderFailure,
                            Retryability = ProviderFailureRetryability.NotRetryable,
                            Scope = ProviderFailureScope.ModelRoute,
                            SanitizedUpstreamMessage = "Unknown execution failure"
                        });
                }

                // Only failover in pre-commit phase (before commit)
                if (!buffer.IsCommitted && failure.Retryability == ProviderFailureRetryability.RetryViaAnotherRoute)
                {
                    // Continue to next attempt - resolver will exclude this route
                    continue;
                }

                // Terminal failure or committed state - do not failover
                return StreamingExecutionOutcome.Failure(failure);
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

    private sealed record ToolCallEvaluation(
        StreamingExecutionOutcome? Outcome,
        AgentGuardResult? Denied,
        ToolCallInvocation? DeniedToolCall);

    /// <summary>
    /// Returns null when the (possibly corrected) tool calls are allowed and the buffer
    /// holds the final response; otherwise the terminal failure outcome.
    /// With the default (disabled) budget this behaves exactly as a single evaluation.
    /// Each correction round clears the buffer, re-runs the stream on the same route and
    /// re-enters the full Agent Guard pipeline.
    /// </summary>
    private async Task<StreamingExecutionOutcome?> EvaluateWithCorrectionAsync(
        StreamingChatRequest request,
        ModelRoute route,
        StreamingExecutionOutcome initial,
        StreamingBuffer buffer,
        CancellationToken cancellationToken)
    {
        var tracker = new CorrectionLoopTracker(_correctionBudget);
        var currentRequest = request;
        var current = initial;

        while (true)
        {
            var evaluation = current.ToolCalls?.Count > 0
                ? await EvaluateToolCallsAsync(current.ToolCalls, route, cancellationToken)
                : new ToolCallEvaluation(null, null, null);

            if (evaluation.Outcome == null)
            {
                return null;
            }

            if (evaluation.Denied == null
                || evaluation.DeniedToolCall == null
                || !tracker.Next(evaluation.Denied).ShouldCorrect)
            {
                return evaluation.Outcome;
            }

            var feedback = CorrectionFeedback.TryBuild(evaluation.Denied, evaluation.DeniedToolCall);
            if (feedback == null)
            {
                // Malformed correction input (e.g. no denial reason): original Deny stands.
                return evaluation.Outcome;
            }

            // The denied attempt's text is not reconstructed from SSE chunks; only the tool call is recorded.
            currentRequest = new StreamingChatRequest
            {
                BaseRequest = CorrectionFeedback.AppendCorrectionTurn(
                    currentRequest.BaseRequest, null, evaluation.DeniedToolCall, feedback),
                Stream = currentRequest.Stream,
                MaxTokens = currentRequest.MaxTokens,
                Temperature = currentRequest.Temperature
            };

            // Discard the denied attempt entirely (also resets commit state).
            buffer.Clear();

            current = await _chatExecutionService.ExecuteStreamingAsync(
                currentRequest, route, buffer, cancellationToken);

            if (!current.IsSuccess)
            {
                return StreamingExecutionOutcome.Failure(
                    current.FailureValue ?? new ProviderFailure
                    {
                        Category = ProviderFailureCategory.UnknownProviderFailure,
                        Retryability = ProviderFailureRetryability.NotRetryable,
                        Scope = ProviderFailureScope.ModelRoute,
                        SanitizedUpstreamMessage = "Unknown execution failure"
                    });
            }

            if (buffer.GetBufferedChunks().Count > 0)
            {
                buffer.Commit();
            }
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
                RawAction = $"{toolCall.Name}({toolCall.Arguments})",
                Payload = toolCall.Arguments
            };

            var guardResult = _agentGuard.Evaluate(action);
            await _activity.RecordAsync(ChatActivityFactory.GuardDecision(route, guardResult), cancellationToken);

            if (!guardResult.IsSuccess)
            {
                return new ToolCallEvaluation(
                    StreamingExecutionOutcome.Failure(new ProviderFailure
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
                        StreamingExecutionOutcome.Failure(new ProviderFailure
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
                        StreamingExecutionOutcome.Failure(new ProviderFailure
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
