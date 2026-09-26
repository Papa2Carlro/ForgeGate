using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public interface IProviderModelStore
{
    ProviderModel? FindByIdentity(ProviderId providerId, string providerNativeModelId);
    ProviderModel? FindById(ProviderModelId id);
    IReadOnlyList<ProviderModel> ListByProvider(ProviderId providerId);
    void Create(ProviderModel model);
    void Update(ProviderModel model);
}
