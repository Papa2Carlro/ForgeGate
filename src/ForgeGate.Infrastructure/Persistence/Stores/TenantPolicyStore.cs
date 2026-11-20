using ForgeGate.Application.Tenants;
using ForgeGate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Infrastructure.Persistence.Stores;

public sealed class TenantPolicyStore : ITenantPolicyStore
{
    private readonly ForgeGateDbContext _db;

    public TenantPolicyStore(ForgeGateDbContext db) => _db = db;

    public IReadOnlyDictionary<string, TenantPolicy> LoadAll()
        => _db.TenantPolicies.AsNoTracking().ToList().ToDictionary(e => e.TenantId, ToPolicy, StringComparer.Ordinal);

    public async Task<IReadOnlyDictionary<string, TenantPolicy>> ListAsync(CancellationToken cancellationToken = default)
        => (await _db.TenantPolicies.AsNoTracking().OrderBy(e => e.TenantId).ToListAsync(cancellationToken))
            .ToDictionary(e => e.TenantId, ToPolicy, StringComparer.Ordinal);

    public async Task<TenantPolicy?> GetAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        var entity = await _db.TenantPolicies.AsNoTracking()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId, cancellationToken);
        return entity == null ? null : ToPolicy(entity);
    }

    public async Task UpsertAsync(string tenantId, TenantPolicy policy, CancellationToken cancellationToken = default)
    {
        var entity = await _db.TenantPolicies.FirstOrDefaultAsync(e => e.TenantId == tenantId, cancellationToken);
        if (entity == null)
        {
            entity = new TenantPolicyEntity { TenantId = tenantId };
            _db.TenantPolicies.Add(entity);
        }

        entity.AllowedModels = policy.AllowedModels?.OrderBy(m => m, StringComparer.Ordinal).ToArray();
        entity.MaxConcurrentRequests = policy.MaxConcurrentRequests;
        entity.RequestsPerMinute = policy.RequestsPerMinute;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        var entity = await _db.TenantPolicies.FirstOrDefaultAsync(e => e.TenantId == tenantId, cancellationToken);
        if (entity == null) return false;
        _db.TenantPolicies.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static TenantPolicy ToPolicy(TenantPolicyEntity e) => new()
    {
        AllowedModels = e.AllowedModels == null ? null : new HashSet<string>(e.AllowedModels, StringComparer.Ordinal),
        MaxConcurrentRequests = e.MaxConcurrentRequests,
        RequestsPerMinute = e.RequestsPerMinute
    };
}
