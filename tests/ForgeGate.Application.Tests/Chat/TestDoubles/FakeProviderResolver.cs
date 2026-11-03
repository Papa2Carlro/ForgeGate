using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Tests.Chat.TestDoubles;

/// <summary>
/// Configurable provider resolver for isolated tests.
/// By default it resolves the supplied adapters for every route, so provider execution
/// failures remain provider execution failures and are never converted into resolution
/// failures. Set <see cref="ChatFailure"/> or <see cref="StreamingFailure"/> to exercise
/// dispatch configuration failures explicitly.
/// </summary>
public sealed class FakeProviderResolver : IProviderResolver
{
    private readonly IChatCompletionProvider? _chatProvider;
    private readonly IStreamingChatCompletionProvider? _streamingProvider;

    public FakeProviderResolver(
        IChatCompletionProvider? chatProvider = null,
        IStreamingChatCompletionProvider? streamingProvider = null)
    {
        _chatProvider = chatProvider;
        _streamingProvider = streamingProvider;
    }

    public ProviderFailure? ChatFailure { get; set; }

    public ProviderFailure? StreamingFailure { get; set; }

    public List<ModelRoute> ChatResolutionCalls { get; } = new();

    public List<ModelRoute> StreamingResolutionCalls { get; } = new();

    public ProviderResolutionOutcome<IChatCompletionProvider> ResolveChatCompletionProvider(ModelRoute route)
    {
        ChatResolutionCalls.Add(route);

        if (ChatFailure is not null)
        {
            return ProviderResolutionOutcome<IChatCompletionProvider>.Failure(ChatFailure);
        }

        return ProviderResolutionOutcome<IChatCompletionProvider>.Success(
            _chatProvider ?? throw new InvalidOperationException("No chat provider configured for the fake resolver."));
    }

    public ProviderResolutionOutcome<IStreamingChatCompletionProvider> ResolveStreamingChatCompletionProvider(ModelRoute route)
    {
        StreamingResolutionCalls.Add(route);

        if (StreamingFailure is not null)
        {
            return ProviderResolutionOutcome<IStreamingChatCompletionProvider>.Failure(StreamingFailure);
        }

        return ProviderResolutionOutcome<IStreamingChatCompletionProvider>.Success(
            _streamingProvider ?? throw new InvalidOperationException("No streaming provider configured for the fake resolver."));
    }
}
