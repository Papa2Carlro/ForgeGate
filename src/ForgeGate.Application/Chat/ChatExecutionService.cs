using ForgeGate.Application.Chat.Activity;
using ForgeGate.Application.Observability;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Chat.Routing.Health;
using ForgeGate.Application.Chat.Routing.Capacity;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Chat;

/// <summary>
/// Application use case coordinator for chat execution.
/// Orchestrates the chat completion flow: validates input, acquires capacity, delegates to provider, returns result.
/// </summary>
public sealed class ChatExecutionService
{
    private readonly IProviderResolver _providerResolver;
    private readonly IRouteHealthFeedback _healthFeedback;
    private readonly IRouteCapacityCoordinator? _capacityCoordinator;
    private readonly IChatActivityRecorder _activity;

    public ChatExecutionService(
        IProviderResolver providerResolver,
        IRouteHealthFeedback healthFeedback,
        IRouteCapacityCoordinator? capacityCoordinator = null,
        IChatActivityRecorder? activityRecorder = null)
    {
        _activity = activityRecorder ?? NullChatActivityRecorder.Instance;
        _providerResolver = providerResolver ?? throw new ArgumentNullException(nameof(providerResolver));
        _healthFeedback = healthFeedback ?? throw new ArgumentNullException(nameof(healthFeedback));
        _capacityCoordinator = capacityCoordinator;
    }

    /// <summary>
    /// Executes a chat completion request through the provider with explicit route identity.
    /// Acquires capacity reservation before execution and releases it in all completion paths.
    /// </summary>
    /// <param name="request">The canonical chat request.</param>
    /// <param name="route">Explicit model route to execute against.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>Application-owned normalized outcome.</returns>
    public async Task<ProviderExecutionOutcome> ExecuteAsync(
        CanonicalChatRequest request,
        ModelRoute route,
        CancellationToken cancellationToken)
    {
        // Application layer validation - basic null checks
        if (request == null)
            throw new ArgumentNullException(nameof(request));

        if (route == null)
            throw new ArgumentNullException(nameof(route));

        if (request.Messages == null || request.Messages.Count == 0)
            throw new ArgumentException("Messages cannot be null or empty", nameof(request.Messages));

        // Resolve the provider before capacity reservation. Dispatch configuration failures
        // must not consume capacity, call upstream, or degrade route health.
        var resolution = _providerResolver.ResolveChatCompletionProvider(route);
        if (!resolution.IsSuccess)
            return ProviderExecutionOutcome.Failure(resolution.FailureValue!);

        var provider = resolution.Provider!;

        // Try to acquire capacity reservation if coordinator is available
        RouteCapacityReservation? reservation = null;
        if (_capacityCoordinator != null)
        {
            var capacityResult = await _capacityCoordinator.TryAcquireAsync(route, cancellationToken);
            if (capacityResult == null || capacityResult.Status == RouteCapacityAcquireStatus.AtCapacity)
            {
                // At capacity - return local failure without calling provider
                var failure = new ProviderFailure
                {
                    Category = ProviderFailureCategory.ConcurrencyLimited,
                    Retryability = ProviderFailureRetryability.NotRetryable,
                    Scope = ProviderFailureScope.ModelRoute,
                    SanitizedUpstreamMessage = "Route capacity limit reached"
                };
                return ProviderExecutionOutcome.Failure(failure);
            }
            reservation = capacityResult.Reservation;
        }

        try
        {
            // Delegate to provider - Application does not contain provider-specific logic
            var outcome = await provider.ExecuteAsync(route, request, cancellationToken);
            await _activity.RecordAsync(
                ChatActivityFactory.ProviderAttempt(route, outcome.IsSuccess, outcome.FailureValue),
                cancellationToken);
            ForgeGateMetrics.ProviderAttempts.Add(1,
                new KeyValuePair<string, object?>("success", outcome.IsSuccess),
                new KeyValuePair<string, object?>("streaming", false));

            // Passive health feedback: observe outcome without altering it
            if (outcome.IsSuccess)
                _healthFeedback.RecordSuccess(route);
            else if (outcome.FailureValue != null)
                _healthFeedback.RecordFailure(route, outcome.FailureValue);

            // Provider failures are expected operational outcomes, returned as typed outcome
            // Do NOT throw for expected provider failures
            return outcome;
        }
        finally
        {
            // Always release reservation if acquired
            reservation?.Dispose();
        }
    }

    /// <summary>
    /// Executes a streaming chat completion request through the provider with explicit route identity.
    /// Buffers chunks in pre-commit phase; releases capacity on all completion paths.
    /// </summary>
    public async Task<StreamingExecutionOutcome> ExecuteStreamingAsync(
        StreamingChatRequest request,
        ModelRoute route,
        StreamingBuffer buffer,
        CancellationToken cancellationToken)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));

        if (route == null)
            throw new ArgumentNullException(nameof(route));

        if (buffer == null)
            throw new ArgumentNullException(nameof(buffer));

        // Validate underlying request
        if (request.BaseRequest.Messages == null || request.BaseRequest.Messages.Count == 0)
            throw new ArgumentException("Messages cannot be null or empty", nameof(request.BaseRequest.Messages));

        // Check cancellation first
        cancellationToken.ThrowIfCancellationRequested();

        // Resolve the streaming provider before capacity reservation. Dispatch configuration
        // failures must not consume capacity, call upstream, or degrade route health.
        var resolution = _providerResolver.ResolveStreamingChatCompletionProvider(route);
        if (!resolution.IsSuccess)
            return StreamingExecutionOutcome.Failure(resolution.FailureValue!);

        var streamingProvider = resolution.Provider!;

        // Try to acquire capacity reservation
        RouteCapacityReservation? reservation = null;
        if (_capacityCoordinator != null)
        {
            var capacityResult = await _capacityCoordinator.TryAcquireAsync(route, cancellationToken);
            if (capacityResult == null || capacityResult.Status == RouteCapacityAcquireStatus.AtCapacity)
            {
                return StreamingExecutionOutcome.Failure(new ProviderFailure
                {
                    Category = ProviderFailureCategory.ConcurrencyLimited,
                    Retryability = ProviderFailureRetryability.NotRetryable,
                    Scope = ProviderFailureScope.ModelRoute,
                    SanitizedUpstreamMessage = "Route capacity limit reached"
                });
            }
            reservation = capacityResult.Reservation;
        }

        try
        {
            // Check cancellation before provider call
            cancellationToken.ThrowIfCancellationRequested();

            // Delegate to streaming provider
            var executionOutcome = await streamingProvider.ExecuteStreamingAsync(route, request, buffer, cancellationToken);
            await _activity.RecordAsync(
                ChatActivityFactory.ProviderAttempt(route, executionOutcome.IsSuccess, executionOutcome.FailureValue),
                cancellationToken);
            ForgeGateMetrics.ProviderAttempts.Add(1,
                new KeyValuePair<string, object?>("success", executionOutcome.IsSuccess),
                new KeyValuePair<string, object?>("streaming", true));

            if (executionOutcome.IsSuccess)
            {
                // Passive health feedback for successful streaming execution
                _healthFeedback.RecordSuccess(route);
                return executionOutcome;
            }

            // Propagate failure with health feedback
            if (executionOutcome.FailureValue != null)
                _healthFeedback.RecordFailure(route, executionOutcome.FailureValue);
            return executionOutcome;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            throw;
        }
        finally
        {
            reservation?.Dispose();
        }
    }
}