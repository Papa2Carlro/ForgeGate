namespace ForgeGate.Infrastructure.Persistence.Entities;

public sealed class TenantMembershipEntity
{
    public string Id { get; set; } = default!;
    public string UserId { get; set; } = default!;
    public string TenantId { get; set; } = default!;
    public string Role { get; set; } = default!;
    public DateTime CreatedAt { get; set; }
}