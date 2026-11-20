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

    /// <summary>Authenticated tenant, when the event originates from a tenant request.</summary>
    public string? TenantId { get; init; }

    /// <summary>
    /// Short, non-sensitive key=value summary (max 512 chars). Never raw prompts, tool
    /// arguments, targets or credentials.
    /// </summary>
    public string? Detail { get; init; }

    public ActivityEvent()
    {
    }
}
