using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using ForgeGate.Infrastructure.Persistence.Mapping;

namespace ForgeGate.Infrastructure.Persistence.Stores;

public class ProviderModelStore : IProviderModelStore
{
    private readonly ForgeGateDbContext _db;
    public ProviderModelStore(ForgeGateDbContext db) => _db = db;

    public ProviderModel? FindByIdentity(ProviderId providerId, string providerNativeModelId)
    {
        var e = _db.ProviderModels.FirstOrDefault(x => x.ProviderId == providerId.Value && x.ProviderNativeModelId == providerNativeModelId);
        return e?.ToDomain();
    }

    public ProviderModel? FindById(ProviderModelId id)
    {
        var e = _db.ProviderModels.FirstOrDefault(x => x.Id == id.Value);
        return e?.ToDomain();
    }

    public IReadOnlyList<ProviderModel> ListByProvider(ProviderId providerId)
    {
        return _db.ProviderModels.Where(x => x.ProviderId == providerId.Value).AsEnumerable().Select(x => x.ToDomain()).ToList();
    }

    public void Create(ProviderModel model)
    {
        _db.ProviderModels.Add(model.ToEntity());
        _db.SaveChanges();
    }

    public void Update(ProviderModel model)
    {
        var e = _db.ProviderModels.First(x => x.Id == model.Id.Value);
        e.ProviderNativeModelId = model.ProviderNativeModelId;
        e.LogicalModelId = model.LogicalModelId?.Value;
        e.DisplayName = model.DisplayName;
        e.AccessTier = model.AccessTier;
        e.Capabilities = (int)model.Capabilities;
        e.LifecycleStatus = (int)model.LifecycleStatus;
        _db.SaveChanges();
    }
}
