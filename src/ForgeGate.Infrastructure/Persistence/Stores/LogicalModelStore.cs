using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using ForgeGate.Infrastructure.Persistence.Mapping;

namespace ForgeGate.Infrastructure.Persistence.Stores;

public class LogicalModelStore : ILogicalModelStore
{
    private readonly ForgeGateDbContext _db;
    public LogicalModelStore(ForgeGateDbContext db) => _db = db;

    public LogicalModel? FindById(LogicalModelId id)
    {
        var e = _db.LogicalModels.FirstOrDefault(x => x.Id == id.Value);
        return e?.ToDomain();
    }

    public LogicalModel? FindByCanonicalName(string canonicalName)
    {
        var e = _db.LogicalModels.FirstOrDefault(x => x.CanonicalName == canonicalName);
        return e?.ToDomain();
    }

    public void Create(LogicalModel model)
    {
        _db.LogicalModels.Add(model.ToEntity());
        _db.SaveChanges();
    }

    public void Update(LogicalModel model)
    {
        var e = _db.LogicalModels.First(x => x.Id == model.Id.Value);
        e.CanonicalName = model.CanonicalName;
        _db.SaveChanges();
    }
}
