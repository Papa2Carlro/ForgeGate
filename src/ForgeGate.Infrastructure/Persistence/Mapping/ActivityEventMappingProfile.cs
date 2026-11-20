using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence.Entities;

namespace ForgeGate.Infrastructure.Persistence.Mapping;

public static class ActivityEventMappingProfile
{
    public static ActivityEventEntity ToEntity(this ActivityEvent model) => new()
    {
        Id = model.Id,
        OccurredAt = model.OccurredAt,
        ActivityType = (int)model.ActivityType,
        ProviderId = model.ProviderId,
        ProviderModelId = model.ProviderModelId,
        CorrelationId = model.CorrelationId,
        Success = model.Success,
        TenantId = model.TenantId,
        Detail = model.Detail
    };

    public static ActivityEvent ToDomain(this ActivityEventEntity entity) => new()
    {
        Id = entity.Id,
        OccurredAt = entity.OccurredAt,
        ActivityType = (ActivityType)entity.ActivityType,
        ProviderId = entity.ProviderId,
        ProviderModelId = entity.ProviderModelId,
        CorrelationId = entity.CorrelationId,
        Success = entity.Success,
        TenantId = entity.TenantId,
        Detail = entity.Detail
    };
}
