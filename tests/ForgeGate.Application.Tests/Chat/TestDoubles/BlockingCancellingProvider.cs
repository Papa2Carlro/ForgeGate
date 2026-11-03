using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Tests.Chat.TestDoubles;

/// <summary>
/// Test double that signals when it has been entered and then waits until the caller's
/// cancellation token is signalled. This makes cancellation-during-upstream-execution
/// deterministic, so tests can prove what happens after capacity has already been acquired.
/// </summary>
public sealed class BlockingCancellingProvider : IChatCompletionProvider, IStreamingChatCompletionProvider
{
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int NonStreamingCallCount { get; private set; }

    public int StreamingCallCount { get; private set; }

    public async Task<ProviderExecutionOutcome> ExecuteAsync(
        ModelRoute route,
        CanonicalChatRequest request,
        CancellationToken cancellationToken)
    {
        NonStreamingCallCount++;
        Entered.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("Unreachable after cancellation.");
    }

    public async Task<StreamingExecutionOutcome> ExecuteStreamingAsync(
        ModelRoute route,
        StreamingChatRequest request,
        StreamingBuffer buffer,
        CancellationToken cancellationToken)
    {
        StreamingCallCount++;
        Entered.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("Unreachable after cancellation.");
    }
}
