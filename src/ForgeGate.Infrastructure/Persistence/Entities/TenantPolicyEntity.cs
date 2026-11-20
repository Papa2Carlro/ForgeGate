namespace ForgeGate.Infrastructure.Persistence.Entities;

public sealed class TenantPolicyEntity
{
    public string TenantId { get; set; } = default!;

    /// <summary>Null = every model; empty = no model.</summary>
    public string[]? AllowedModels { get; set; }

    public int? MaxConcurrentRequests { get; set; }
    public int? RequestsPerMinute { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
