namespace ForgeGate.Infrastructure.Persistence.Entities;

public sealed class ActivityEventEntity
{
    public string Id { get; set; } = default!;
    public DateTimeOffset OccurredAt { get; set; }
    public int ActivityType { get; set; }
    public string? ProviderId { get; set; }
    public string? ProviderModelId { get; set; }
    public string? CorrelationId { get; set; }
    public bool Success { get; set; }
    public string? TenantId { get; set; }
    public string? Detail { get; set; }
}
