using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public interface IProviderCatalogIngestionService
{
    Task IngestAsync(ProviderId providerId, CancellationToken cancellationToken = default);
}
