using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Tests.Providers;

public class CatalogContractTests
{
    [Fact]
    public void CatalogEntry_HasRequiredFields()
    {
        var entry = new CatalogEntry
        {
            ProviderId = ProviderId.From("test-provider"),
            NativeModelId = "test/model",
            AccessTier = "free",
            Capabilities = ModelCapability.Tools
        };
        Assert.Equal("test/model", entry.NativeModelId);
        Assert.Equal("free", entry.AccessTier);
        Assert.Equal(ModelCapability.Tools, entry.Capabilities);
        Assert.Null(entry.LogicalModelAlias); // nullable by default
    }

    [Fact]
    public void CatalogResponse_HasRequiredFields()
    {
        var response = new CatalogResponse
        {
            ProviderId = ProviderId.From("test-provider"),
            Entries = new List<CatalogEntry>(),
            SourceEndpoint = "https://example.com/v1/models",
            RetrievedAt = DateTimeOffset.UtcNow
        };
        Assert.NotNull(response.Entries);
        Assert.NotEmpty(response.SourceEndpoint);
    }

    [Fact]
    public void IProviderCatalog_DiscoverAsync_Signature()
    {
        // Contract verification: interface exists with correct signature.
        Assert.NotNull(typeof(IProviderCatalog));
        var method = typeof(IProviderCatalog).GetMethod("DiscoverAsync");
        Assert.NotNull(method);
        Assert.Equal(typeof(Task<CatalogResponse>), method!.ReturnType);
    }
}
