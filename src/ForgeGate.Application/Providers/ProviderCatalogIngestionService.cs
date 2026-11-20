using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public class ProviderCatalogIngestionService : IProviderCatalogIngestionService
{
    private readonly IProviderCatalog _catalog;
    private readonly IProviderModelStore _store;
    private readonly IActivityStore _activityStore;
    private readonly ILogicalModelMapping _mapping;

    public ProviderCatalogIngestionService(
        IProviderCatalog catalog,
        IProviderModelStore store,
        IActivityStore activityStore,
        ILogicalModelMapping? mapping = null)
    {
        _mapping = mapping ?? StaticLogicalModelMapping.Empty;
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _activityStore = activityStore ?? throw new ArgumentNullException(nameof(activityStore));
    }

    public async Task IngestAsync(ProviderId providerId, CancellationToken cancellationToken = default)
    {
        var response = await _catalog.DiscoverAsync(providerId, cancellationToken);
        if (response == null || response.Entries == null)
        {
            await _activityStore.AppendAsync(new ActivityEvent
            {
                Id = Guid.NewGuid().ToString(),
                OccurredAt = DateTimeOffset.UtcNow,
                ActivityType = ActivityType.CatalogDiscovery,
                ProviderId = providerId.Value,
                ProviderModelId = null,
                CorrelationId = null,
                Success = false
            }, cancellationToken);
            throw new InvalidOperationException("Discovery produced an invalid snapshot.");
        }

        await _activityStore.AppendAsync(new ActivityEvent
        {
            Id = Guid.NewGuid().ToString(),
            OccurredAt = DateTimeOffset.UtcNow,
            ActivityType = ActivityType.CatalogDiscovery,
            ProviderId = providerId.Value,
            ProviderModelId = null,
            CorrelationId = null,
            Success = true
        }, cancellationToken);

        var snapshotIds = new HashSet<string>();
        foreach (var entry in response.Entries)
        {
            snapshotIds.Add(entry.NativeModelId);
            var existing = _store.FindByIdentity(providerId, entry.NativeModelId);
            if (existing == null)
            {
                var model = new ProviderModel
                {
                    Id = ProviderModelId.From(Guid.NewGuid().ToString()),
                    ProviderId = providerId,
                    ProviderNativeModelId = entry.NativeModelId,
                    LogicalModelId = _mapping.Resolve(providerId, entry.NativeModelId),
                    DisplayName = entry.DisplayName,
                    AccessTier = entry.AccessTier,
                    Capabilities = entry.Capabilities,
                    LifecycleStatus = ProviderModelLifecycleStatus.Active
                };
                _store.Create(model);
            }
            else
            {
                var mapped = _mapping.Resolve(providerId, entry.NativeModelId) ?? existing.LogicalModelId;
                bool metadataChanged = existing.DisplayName != entry.DisplayName
                    || existing.AccessTier != entry.AccessTier
                    || existing.Capabilities != entry.Capabilities
                    || existing.LogicalModelId != mapped;

                if (metadataChanged || existing.LifecycleStatus != ProviderModelLifecycleStatus.Active)
                {
                    var updated = new ProviderModel
                    {
                        Id = existing.Id,
                        ProviderId = existing.ProviderId,
                        ProviderNativeModelId = existing.ProviderNativeModelId,
                        LogicalModelId = mapped,
                        DisplayName = entry.DisplayName,
                        AccessTier = entry.AccessTier,
                        Capabilities = entry.Capabilities,
                        LifecycleStatus = ProviderModelLifecycleStatus.Active
                    };
                    _store.Update(updated);
                }
            }
        }

        var existingForProvider = _store.ListByProvider(providerId);
        foreach (var existing in existingForProvider)
        {
            if (!snapshotIds.Contains(existing.ProviderNativeModelId)
                && existing.LifecycleStatus != ProviderModelLifecycleStatus.Unavailable)
            {
                var unavailable = new ProviderModel
                {
                    Id = existing.Id,
                    ProviderId = existing.ProviderId,
                    ProviderNativeModelId = existing.ProviderNativeModelId,
                    LogicalModelId = existing.LogicalModelId,
                    DisplayName = existing.DisplayName,
                    AccessTier = existing.AccessTier,
                    Capabilities = existing.Capabilities,
                    LifecycleStatus = ProviderModelLifecycleStatus.Unavailable
                };
                _store.Update(unavailable);
            }
        }
    }
}
