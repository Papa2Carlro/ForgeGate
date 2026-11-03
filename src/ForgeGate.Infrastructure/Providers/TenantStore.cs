using System.Threading;
using System.Threading.Tasks;
using ForgeGate.Application.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;

namespace ForgeGate.Infrastructure.Providers;

/// <summary>
/// Implementation of IForgeGateTenantStore that checks tenant activity using the database context.
/// </summary>
public class TenantStore : IForgeGateTenantStore
{
    private readonly ForgeGateDbContext _db;

    public TenantStore(ForgeGateDbContext db) => _db = db;

    public async Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        return await Task.FromResult(_db.Tenants.Any(t => t.Id == tenantId && t.IsActive));
    }
}