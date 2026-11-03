namespace ForgeGate.Infrastructure.Persistence.Entities;

public sealed class TenantEntity
{
    public string Id { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string Kind { get; set; } = default!;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}