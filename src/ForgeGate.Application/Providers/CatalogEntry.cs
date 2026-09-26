using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public sealed record CatalogEntry
{
    public required ProviderId ProviderId { get; init; }
    public required string NativeModelId { get; init; }
    public string? DisplayName { get; init; }
    public string? LogicalModelAlias { get; init; }
    public required string AccessTier { get; init; }
    public required ModelCapability Capabilities { get; init; }
}
