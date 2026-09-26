namespace ForgeGate.Domain.Providers;

public sealed record ProviderModel
{
    public required ProviderModelId Id { get; init; }
    public required ProviderId ProviderId { get; init; }
    public required string ProviderNativeModelId { get; init; }
    public LogicalModelId? LogicalModelId { get; init; }
    public string? DisplayName { get; init; }
    public string AccessTier { get; init; } = string.Empty;
    public ModelCapability Capabilities { get; init; }
    public ProviderModelLifecycleStatus LifecycleStatus { get; init; }

    public ProviderModel()
    {
    }
}
