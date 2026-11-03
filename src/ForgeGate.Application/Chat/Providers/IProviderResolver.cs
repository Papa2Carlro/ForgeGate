using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Chat.Providers;

/// <summary>
/// Application-owned contract for resolving a provider adapter from an explicit model route.
/// Resolution is a pure mapping by <see cref="ModelRoute.ProviderId"/>; it performs no I/O,
/// no default-provider fallback, and no capability inference.
/// </summary>
public interface IProviderResolver
{
    /// <summary>
    /// Resolves the non-streaming provider adapter for the selected route.
    /// </summary>
    /// <param name="route">The selected model route.</param>
    /// <returns>
    /// A successful outcome with a non-null adapter, or a failed outcome with a terminal
    /// provider configuration failure. Unknown and null/default provider identifiers fail.
    /// </returns>
    ProviderResolutionOutcome<IChatCompletionProvider> ResolveChatCompletionProvider(ModelRoute route);

    /// <summary>
    /// Resolves the streaming provider adapter for the selected route.
    /// </summary>
    /// <param name="route">The selected model route.</param>
    /// <returns>
    /// A successful outcome with a non-null adapter, or a failed outcome with a terminal
    /// provider configuration failure. Providers without verified streaming support fail.
    /// </returns>
    ProviderResolutionOutcome<IStreamingChatCompletionProvider> ResolveStreamingChatCompletionProvider(ModelRoute route);
}
