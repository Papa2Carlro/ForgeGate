using ForgeGate.Application.Bootstrap;
using ForgeGate.Application.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Infrastructure.Bootstrap;

public sealed class ForgeBootstrap : IForgeBootstrap
{
    private readonly ForgeGateDbContext _db;
    private readonly IApiKeyStore _keys;

    public ForgeBootstrap(ForgeGateDbContext db, IApiKeyStore apiKeyStore)
    {
        _db = db;
        _keys = apiKeyStore;
    }

    public Task ApplyMigrationsAsync(CancellationToken cancellationToken = default)
        => _db.Database.MigrateAsync(cancellationToken);

    public async Task<BootstrapResult> IssueTenantKeyAsync(
        string tenantId,
        string email,
        string keyName = "default",
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
            throw new ArgumentException("tenantId is required.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("email is required.", nameof(email));

        var normalizedEmail = email.Trim().ToUpperInvariant();
        var now = DateTime.UtcNow;
        var tenantCreated = false;
        var userCreated = false;

        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
        if (tenant == null)
        {
            tenant = new TenantEntity
            {
                Id = tenantId,
                Name = tenantId,
                Kind = "organization",
                IsActive = true,
                CreatedAt = now
            };
            _db.Tenants.Add(tenant);
            await _db.SaveChangesAsync(cancellationToken);
            tenantCreated = true;
        }
        else if (!tenant.IsActive)
        {
            throw new InvalidOperationException($"Tenant '{tenantId}' exists but is inactive.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(
            u => u.NormalizedEmail == normalizedEmail, cancellationToken);
        if (user == null)
        {
            user = new UserEntity
            {
                Id = Guid.NewGuid().ToString(),
                Email = email.Trim(),
                NormalizedEmail = normalizedEmail,
                IsActive = true,
                CreatedAt = now
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync(cancellationToken);
            userCreated = true;
        }
        else if (!user.IsActive)
        {
            throw new InvalidOperationException($"User '{email}' exists but is inactive.");
        }

        var membership = await _db.TenantMemberships.FirstOrDefaultAsync(
            m => m.TenantId == tenantId && m.UserId == user.Id, cancellationToken);
        if (membership == null)
        {
            _db.TenantMemberships.Add(new TenantMembershipEntity
            {
                Id = Guid.NewGuid().ToString(),
                TenantId = tenantId,
                UserId = user.Id,
                Role = "Owner",
                CreatedAt = now
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        var (plaintext, _) = await _keys.CreateAsync(tenantId, user.Id, keyName, cancellationToken);
        var keyEntity = await _db.ApiKeys
            .AsNoTracking()
            .Where(k => k.TenantId == tenantId && k.CreatedByUserId == user.Id)
            .OrderByDescending(k => k.CreatedAt)
            .FirstAsync(cancellationToken);

        return new BootstrapResult(tenantId, user.Id, keyEntity.Id, plaintext, tenantCreated, userCreated);
    }
}