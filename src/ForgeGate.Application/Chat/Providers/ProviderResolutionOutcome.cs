namespace ForgeGate.Application.Chat.Providers;

/// <summary>
/// Application-owned outcome of provider resolution.
/// Represents exactly one state: success with a non-null adapter, or failure with a non-null
/// provider failure. No default-provider fallback is representable.
/// </summary>
/// <typeparam name="TProvider">The provider adapter contract being resolved.</typeparam>
public sealed class ProviderResolutionOutcome<TProvider>
    where TProvider : class
{
    private ProviderResolutionOutcome(bool isSuccess, TProvider? provider, ProviderFailure? failure)
    {
        IsSuccess = isSuccess;
        Provider = provider;
        FailureValue = failure;
    }

    public bool IsSuccess { get; }

    /// <summary>Non-null when <see cref="IsSuccess"/> is <c>true</c>.</summary>
    public TProvider? Provider { get; }

    /// <summary>Non-null when <see cref="IsSuccess"/> is <c>false</c>.</summary>
    public ProviderFailure? FailureValue { get; }

    public static ProviderResolutionOutcome<TProvider> Success(TProvider provider) =>
        new(true, provider ?? throw new ArgumentNullException(nameof(provider)), null);

    public static ProviderResolutionOutcome<TProvider> Failure(ProviderFailure failure) =>
        new(false, null, failure ?? throw new ArgumentNullException(nameof(failure)));
}
