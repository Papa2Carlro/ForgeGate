using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence.Entities;

namespace ForgeGate.Infrastructure.Persistence.Mapping;

public static class ProviderMappingProfile
{
    public static ProviderEntity ToEntity(this Provider provider) => new()
    {
        Id = provider.Id.Value,
        Name = provider.Name
    };

    public static Provider ToDomain(this ProviderEntity entity) => new()
    {
        Id = ProviderId.From(entity.Id),
        Name = entity.Name
    };
}
