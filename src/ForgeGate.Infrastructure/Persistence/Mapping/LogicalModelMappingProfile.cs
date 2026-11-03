using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence.Entities;

namespace ForgeGate.Infrastructure.Persistence.Mapping;

public static class LogicalModelMappingProfile
{
    public static LogicalModelEntity ToEntity(this LogicalModel model) => new()
    {
        Id = model.Id.Value,
        CanonicalName = model.CanonicalName
    };

    public static LogicalModel ToDomain(this LogicalModelEntity entity) => new()
    {
        Id = LogicalModelId.From(entity.Id),
        CanonicalName = entity.CanonicalName
    };
}
