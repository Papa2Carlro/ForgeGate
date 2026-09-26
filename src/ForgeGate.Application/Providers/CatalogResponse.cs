using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public sealed record CatalogResponse
{
    public required ProviderId ProviderId { get; init; }
    public required IReadOnlyList<CatalogEntry> Entries { get; init; }
    public required string SourceEndpoint { get; init; }
    public required DateTimeOffset RetrievedAt { get; init; }
}
