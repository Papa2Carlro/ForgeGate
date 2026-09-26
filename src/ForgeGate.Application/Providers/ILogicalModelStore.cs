using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public interface ILogicalModelStore
{
    LogicalModel? FindById(LogicalModelId id);
    LogicalModel? FindByCanonicalName(string canonicalName);
    void Create(LogicalModel model);
    void Update(LogicalModel model);
}
