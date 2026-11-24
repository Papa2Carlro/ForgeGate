using ForgeGate.Application.Bootstrap;
using ForgeGate.Application.Providers;
using ForgeGate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Infrastructure.Bootstrap;

public sealed class AdminTenantKeys : IAdminTenantKeys
{
    private readonly ForgeGateDbContext _db;
    private readonly IApiKeyStore _keys;

    public AdminTenantKeys(ForgeGateDbContext db, IApiKeyStore keys)
    {
        _db = db;
        _keys = keys;
    }

    public async Task<IssuedApiKey> IssueAsync(string tenantId, string name, CancellationToken cancellationToken = default)
    {
        var actor = await ResolveActorAsync(tenantId, cancellationToken)
            ?? throw new InvalidOperationException(
                "Tenant has no active Owner/Admin user. Run bootstrap first.");

        var (plaintext, _) = await _keys.CreateAsync(tenantId, actor, name, cancellationToken);
        var key = await _db.ApiKeys.AsNoTracking()
            .Where(k => k.TenantId == tenantId && k.CreatedByUserId == actor)
            .OrderByDescending(k => k.CreatedAt)
            .FirstAsync(cancellationToken);

        return new IssuedApiKey(key.Id, plaintext, key.Name);
    }

    public async Task<IReadOnlyCollection<ApiKeyMetadata>> ListAsync(
        string tenantId, CancellationToken cancellationToken = default)
    {
        var actor = await ResolveActorAsync(tenantId, cancellationToken)
            ?? throw new InvalidOperationException("Tenant has no active Owner/Admin user.");
        return await _keys.ListByTenantAsync(tenantId, actor, cancellationToken);
    }

    public async Task<bool> RevokeAsync(string tenantId, string keyId, CancellationToken cancellationToken = default)
    {
        var actor = await ResolveActorAsync(tenantId, cancellationToken);
        if (actor == null) return false;
        return await _keys.RevokeAsync(tenantId, keyId, actor, cancellationToken);
    }

    private async Task<string?> ResolveActorAsync(string tenantId, CancellationToken cancellationToken)
    {
        var tenantActive = await _db.Tenants.AnyAsync(
            t => t.Id == tenantId && t.IsActive, cancellationToken);
        if (!tenantActive) return null;

        var member = await _db.TenantMemberships
            .Where(m => m.TenantId == tenantId && (m.Role == "Owner" || m.Role == "Admin"))
            .OrderBy(m => m.UserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (member == null) return null;

        var active = await _db.Users.AnyAsync(
            u => u.Id == member.UserId && u.IsActive, cancellationToken);
        return active ? member.UserId : null;
    }
}