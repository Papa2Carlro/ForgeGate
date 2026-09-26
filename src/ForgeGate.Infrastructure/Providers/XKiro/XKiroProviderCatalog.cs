using System.Net.Http.Json;
using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using Microsoft.Extensions.Configuration;

namespace ForgeGate.Infrastructure.Providers.XKiro;

public sealed class XKiroProviderCatalog : IProviderCatalog
{
    private readonly HttpClient _httpClient;
    private readonly string _endpoint;
    private readonly string _apiKey;

    public XKiroProviderCatalog(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _endpoint = configuration["XKiro:Endpoint"] ?? "https://api.xkiro.com/v1/models";
        _apiKey = configuration["XKiro:ApiKey"]?.Trim() ?? string.Empty;
    }

    public async Task<CatalogResponse> DiscoverAsync(ProviderId providerId, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(_apiKey))
        {
            _httpClient.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _apiKey);
        }

        var response = await _httpClient.GetAsync(_endpoint, cancellationToken);
        response.EnsureSuccessStatusCode();

        var catalog = await response.Content.ReadFromJsonAsync<XKiroCatalogResponse>(
            cancellationToken: cancellationToken);

        var entries = (catalog?.Data ?? new List<XKiroCatalogItem>())
            .Select(item => new CatalogEntry
            {
                ProviderId = providerId,
                NativeModelId = item.Id,
                DisplayName = item.DisplayName,
                LogicalModelAlias = null,
                AccessTier = item.AccessTier ?? "unknown",
                Capabilities = MapCapabilities(item.Capabilities)
            })
            .ToList();

        return new CatalogResponse
        {
            ProviderId = providerId,
            Entries = entries,
            SourceEndpoint = _endpoint,
            RetrievedAt = DateTimeOffset.UtcNow
        };
    }

    private static ModelCapability MapCapabilities(XKiroCapabilities? capabilities)
    {
        if (capabilities == null) return ModelCapability.None;
        var result = ModelCapability.None;
        if (capabilities.Tools) result |= ModelCapability.Tools;
        return result;
    }
}
