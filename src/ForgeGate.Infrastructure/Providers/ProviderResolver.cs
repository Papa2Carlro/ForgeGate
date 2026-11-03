using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Providers.OpenAICompatible;
using ForgeGate.Infrastructure.Providers.XKiro;

namespace ForgeGate.Infrastructure.Providers;

public sealed class ProviderResolver : IProviderResolver
{
    private const string OpenAi = "openai";
    private const string XKiro = "xkiro";

    private readonly OpenAIChatCompletionProvider _openAiChatCompletionProvider;
    private readonly XKiroChatCompletionProvider _xKiroChatCompletionProvider;
    private readonly OpenAIStreamingChatCompletionProvider _openAiStreamingChatCompletionProvider;

    public ProviderResolver(
        OpenAIChatCompletionProvider openAiChatCompletionProvider,
        XKiroChatCompletionProvider xKiroChatCompletionProvider,
        OpenAIStreamingChatCompletionProvider openAiStreamingChatCompletionProvider)
    {
        _openAiChatCompletionProvider = openAiChatCompletionProvider ?? throw new ArgumentNullException(nameof(openAiChatCompletionProvider));
        _xKiroChatCompletionProvider = xKiroChatCompletionProvider ?? throw new ArgumentNullException(nameof(xKiroChatCompletionProvider));
        _openAiStreamingChatCompletionProvider = openAiStreamingChatCompletionProvider ?? throw new ArgumentNullException(nameof(openAiStreamingChatCompletionProvider));
    }

    public ProviderResolutionOutcome<IChatCompletionProvider> ResolveChatCompletionProvider(ModelRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);

        if (IsProvider(route.ProviderId, OpenAi))
        {
            return ProviderResolutionOutcome<IChatCompletionProvider>.Success(_openAiChatCompletionProvider);
        }

        if (IsProvider(route.ProviderId, XKiro))
        {
            return ProviderResolutionOutcome<IChatCompletionProvider>.Success(_xKiroChatCompletionProvider);
        }

        return ProviderResolutionOutcome<IChatCompletionProvider>.Failure(CreateConfigurationFailure());
    }

    public ProviderResolutionOutcome<IStreamingChatCompletionProvider> ResolveStreamingChatCompletionProvider(ModelRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);

        if (IsProvider(route.ProviderId, OpenAi))
        {
            return ProviderResolutionOutcome<IStreamingChatCompletionProvider>.Success(_openAiStreamingChatCompletionProvider);
        }

        return ProviderResolutionOutcome<IStreamingChatCompletionProvider>.Failure(CreateConfigurationFailure());
    }

    private static bool IsProvider(ProviderId providerId, string expected)
    {
        var value = providerId.Value;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase);
    }

    private static ProviderFailure CreateConfigurationFailure() => new()
    {
        Category = ProviderFailureCategory.ProviderConfigurationFailure,
        Retryability = ProviderFailureRetryability.NotRetryable,
        Scope = ProviderFailureScope.ModelRoute,
        SanitizedUpstreamMessage = "The requested provider is not configured or does not support this operation."
    };
}
