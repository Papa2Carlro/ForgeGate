namespace ForgeGate.Domain.Providers;

public sealed record ActivityEvent
{
    public required string Id { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required ActivityType ActivityType { get; init; }
    public string? ProviderId { get; init; }
    public string? ProviderModelId { get; init; }
    public string? CorrelationId { get; init; }
    public required bool Success { get; init; }

    public ActivityEvent()
    {
    }
}
