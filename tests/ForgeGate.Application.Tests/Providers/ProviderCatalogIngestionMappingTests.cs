using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Tests.Providers;

public class ProviderCatalogIngestionMappingTests
{
    private static readonly ProviderId Provider = ProviderId.From("xkiro");

    private sealed class FakeCatalog(params string[] nativeIds) : IProviderCatalog
    {
        public Task<CatalogResponse> DiscoverAsync(ProviderId providerId, CancellationToken cancellationToken = default)
            => Task.FromResult(new CatalogResponse
            {
                ProviderId = providerId,
                SourceEndpoint = "test",
                RetrievedAt = DateTimeOffset.UtcNow,
                Entries = nativeIds.Select(id => new CatalogEntry
                {
                    ProviderId = providerId,
                    NativeModelId = id,
                    AccessTier = "free",
                    Capabilities = ModelCapability.Tools
                }).ToList()
            });
    }

    private sealed class FakeStore : IProviderModelStore
    {
        public readonly Dictionary<string, ProviderModel> Items = new();
        public ProviderModel? FindByIdentity(ProviderId p, string n) => Items.GetValueOrDefault(n);
        public ProviderModel? FindById(ProviderModelId id) => Items.Values.FirstOrDefault(m => m.Id.Equals(id));
        public IReadOnlyList<ProviderModel> ListByProvider(ProviderId p) => Items.Values.ToList();
        public void Create(ProviderModel model) => Items[model.ProviderNativeModelId] = model;
        public void Update(ProviderModel model) => Items[model.ProviderNativeModelId] = model;
    }

    private sealed class FakeActivity : IActivityStore
    {
        public Task AppendAsync(ActivityEvent e, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default) => Task.CompletedTask;
    }

    private static StaticLogicalModelMapping Map(string native, string logical) => new(
        new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["xkiro"] = new Dictionary<string, string> { [native] = logical }
        });

    [Fact]
    public async Task MappedModel_GetsLogicalId_UnmappedStaysNull()
    {
        var store = new FakeStore();
        var svc = new ProviderCatalogIngestionService(
            new FakeCatalog("native/a", "native/b"), store, new FakeActivity(), Map("native/a", "gpt-fast"));

        await svc.IngestAsync(Provider);

        Assert.Equal("gpt-fast", store.Items["native/a"].LogicalModelId!.Value.Value);
        Assert.Null(store.Items["native/b"].LogicalModelId);
    }

    [Fact]
    public async Task ExistingUnmappedModel_IsUpdatedWhenMappingAppears()
    {
        var store = new FakeStore();
        await new ProviderCatalogIngestionService(new FakeCatalog("native/a"), store, new FakeActivity())
            .IngestAsync(Provider);
        Assert.Null(store.Items["native/a"].LogicalModelId);

        await new ProviderCatalogIngestionService(new FakeCatalog("native/a"), store, new FakeActivity(), Map("native/a", "gpt-fast"))
            .IngestAsync(Provider);

        Assert.Equal("gpt-fast", store.Items["native/a"].LogicalModelId!.Value.Value);
    }

    [Fact]
    public async Task ExistingMapping_IsKeptWhenMappingRemoved()
    {
        var store = new FakeStore();
        await new ProviderCatalogIngestionService(new FakeCatalog("native/a"), store, new FakeActivity(), Map("native/a", "gpt-fast"))
            .IngestAsync(Provider);

        await new ProviderCatalogIngestionService(new FakeCatalog("native/a"), store, new FakeActivity())
            .IngestAsync(Provider);

        Assert.Equal("gpt-fast", store.Items["native/a"].LogicalModelId!.Value.Value);
    }

    [Fact]
    public void StaticMapping_IgnoresBlankEntries_AndIsProviderScoped()
    {
        var mapping = new StaticLogicalModelMapping(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["xkiro"] = new Dictionary<string, string> { ["a"] = "x", ["b"] = " " }
        });
        Assert.NotNull(mapping.Resolve(Provider, "a"));
        Assert.Null(mapping.Resolve(Provider, "b"));
        Assert.Null(mapping.Resolve(ProviderId.From("other"), "a"));
    }
}
