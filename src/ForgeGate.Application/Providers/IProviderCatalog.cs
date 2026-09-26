using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public interface IProviderCatalog
{
    Task<CatalogResponse> DiscoverAsync(ProviderId providerId, CancellationToken cancellationToken = default);
}
