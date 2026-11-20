using System.Text.Json.Serialization;

namespace ForgeGate.Infrastructure.Providers.XKiro;

public sealed record XKiroCatalogItem
{
    public required string Id { get; init; }

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; init; }

    [JsonPropertyName("access_tier")]
    public string? AccessTier { get; init; }
    public XKiroCapabilities? Capabilities { get; init; }
}

public sealed record XKiroCapabilities
{
    public bool Tools { get; init; }
    public bool Vision { get; init; }
    public bool Reasoning { get; init; }
}

public sealed record XKiroCatalogResponse
{
    public required List<XKiroCatalogItem> Data { get; init; }
}
