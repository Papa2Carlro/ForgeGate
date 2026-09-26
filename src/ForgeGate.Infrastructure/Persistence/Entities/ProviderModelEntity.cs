namespace ForgeGate.Infrastructure.Persistence.Entities;

public sealed class ProviderModelEntity
{
    public string Id { get; set; } = default!;
    public string ProviderId { get; set; } = default!;
    public string ProviderNativeModelId { get; set; } = default!;
    public string? LogicalModelId { get; set; }
    public string? DisplayName { get; set; }
    public string AccessTier { get; set; } = string.Empty;
    public int Capabilities { get; set; }
    public int LifecycleStatus { get; set; }
}
