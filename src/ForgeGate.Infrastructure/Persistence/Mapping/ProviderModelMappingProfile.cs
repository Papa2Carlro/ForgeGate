using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence.Entities;

namespace ForgeGate.Infrastructure.Persistence.Mapping;

public static class ProviderModelMappingProfile
{
    public static ProviderModelEntity ToEntity(this ProviderModel model) => new()
    {
        Id = model.Id.Value,
        ProviderId = model.ProviderId.Value,
        ProviderNativeModelId = model.ProviderNativeModelId,
        LogicalModelId = model.LogicalModelId?.Value,
        DisplayName = model.DisplayName,
        AccessTier = model.AccessTier,
        Capabilities = (int)model.Capabilities,
        LifecycleStatus = (int)model.LifecycleStatus
    };

    public static ProviderModel ToDomain(this ProviderModelEntity entity) => new()
    {
        Id = ProviderModelId.From(entity.Id),
        ProviderId = ProviderId.From(entity.ProviderId),
        ProviderNativeModelId = entity.ProviderNativeModelId,
        LogicalModelId = entity.LogicalModelId is not null ? LogicalModelId.From(entity.LogicalModelId) : null,
        DisplayName = entity.DisplayName,
        AccessTier = entity.AccessTier,
        Capabilities = (ModelCapability)entity.Capabilities,
        LifecycleStatus = (ProviderModelLifecycleStatus)entity.LifecycleStatus
    };
}
