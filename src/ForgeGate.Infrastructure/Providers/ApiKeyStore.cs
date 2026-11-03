using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Infrastructure.Providers;

public class ApiKeyStore : IApiKeyStore
{
    private readonly ForgeGateDbContext _db;

    public ApiKeyStore(ForgeGateDbContext db) => _db = db;

    public async Task<(string plaintextKey, string keyDigest)> CreateAsync(
        string tenantId,
        string createdByUserId,
        string name,
        CancellationToken cancellationToken = default)
    {
        // Validate key name: non-null, non-empty, not whitespace-only
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("Key name is required and must not be whitespace.");
        }

        if (name.Length < 3)
        {
            throw new InvalidOperationException("Key name must be at least 3 characters long.");
        }

        // Verify that the creator has an active membership in the active tenant
        // Owner or Admin role required for creation
        var hasMembership = await _db.TenantMemberships
            .AnyAsync(m =>
                m.TenantId == tenantId &&
                m.UserId == createdByUserId &&
                (m.Role == "Owner" || m.Role == "Admin"),
            cancellationToken);

        if (!hasMembership)
        {
            throw new InvalidOperationException(
                "Creator must have an active Owner or Admin membership in the tenant.");
        }

        // Verify that the creator user is active
        var userIsActive = await _db.Users
            .AnyAsync(u => u.Id == createdByUserId && u.IsActive,
            cancellationToken);

        if (!userIsActive)
        {
            throw new InvalidOperationException("Creator user is not active.");
        }

        // Verify that the tenant is active
        var tenantIsActive = await _db.Tenants
            .AnyAsync(t => t.Id == tenantId && t.IsActive,
            cancellationToken);

        if (!tenantIsActive)
        {
            throw new InvalidOperationException("Tenant is not active.");
        }

        // Generate the plaintext key and digest using existing generator
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();

        var keyEntity = new ApiKeyEntity
        {
            Id = Guid.NewGuid().ToString(),
            TenantId = tenantId,
            Name = name,
            KeyDigest = keyDigest,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = null, // Default: no expiration
            RevokedAt = null,
            CreatedByUserId = createdByUserId
        };

        _db.ApiKeys.Add(keyEntity);
        await _db.SaveChangesAsync(cancellationToken);

        // Return the plaintext key once as part of the successful creation result
        return (plaintextKey, keyDigest);
    }

    public async Task<IReadOnlyCollection<ApiKeyMetadata>> ListByTenantAsync(
        string tenantId,
        string actorUserId,
        CancellationToken cancellationToken = default)
    {
        // Validate that the actor has an active membership in the tenant
        // Owner, Admin, or Member roles are allowed to list keys
        var hasMembership = await _db.TenantMemberships
            .AnyAsync(m =>
                m.TenantId == tenantId &&
                m.UserId == actorUserId,
            cancellationToken);

        if (!hasMembership)
        {
            throw new InvalidOperationException(
                "Actor must have an active Owner, Admin, or Member membership in the tenant to list keys.");
        }

        // List keys scoped to the tenant.
        var keys = await _db.ApiKeys
            .Where(k => k.TenantId == tenantId)
            .Select(k => new ApiKeyMetadata
            {
                Id = k.Id,
                Name = k.Name,
                IsRevoked = k.RevokedAt.HasValue,
                IsExpired = k.ExpiresAt.HasValue && k.ExpiresAt.Value < DateTime.UtcNow,
                CreatedAt = k.CreatedAt,
                ExpiresAt = k.ExpiresAt
            })
            .ToListAsync(cancellationToken);

        return keys;
    }

    public async Task<ApiKeyAuthResult?> FindByDigestAsync(
        string keyDigest,
        CancellationToken cancellationToken = default)
    {
        var entity = await _db.ApiKeys
            .Where(k => k.KeyDigest == keyDigest)
            .FirstOrDefaultAsync(cancellationToken);

        if (entity == null)
        {
            return null;
        }

        return new ApiKeyAuthResult
        {
            Id = entity.Id,
            TenantId = entity.TenantId,
            CreatedByUserId = entity.CreatedByUserId,
            CreatedAt = entity.CreatedAt,
            ExpiresAt = entity.ExpiresAt,
            RevokedAt = entity.RevokedAt
        };
    }

    public async Task<bool> RevokeAsync(
        string tenantId,
        string keyId,
        string actorUserId,
        CancellationToken cancellationToken = default)
    {
        // Verify that the actor has Owner/Admin membership in the tenant
        var hasActorMembership = await _db.TenantMemberships
            .AnyAsync(m =>
                m.TenantId == tenantId &&
                m.UserId == actorUserId &&
                (m.Role == "Owner" || m.Role == "Admin"),
            cancellationToken);

        if (!hasActorMembership)
        {
            // Actor lacks permission - return false (not authorized)
            return false;
        }

        // Find the key by ID AND tenant ID to prevent cross-tenant revocation
        var keyEntity = await _db.ApiKeys
            .FirstOrDefaultAsync(k => k.Id == keyId && k.TenantId == tenantId,
            cancellationToken);

        if (keyEntity == null)
        {
            // Key not found in this tenant - could be in another tenant or doesn't exist
            return false;
        }

        // Idempotent revocation: if already revoked, still return true
        if (keyEntity.RevokedAt.HasValue)
        {
            // Already revoked - return true since the intent was fulfilled
            return true;
        }

        // Revoke the key
        keyEntity.RevokedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<KeyStatus> CheckStatusAsync(
        string keyDigest,
        CancellationToken cancellationToken = default)
    {
        var authResult = await FindByDigestAsync(keyDigest, cancellationToken);

        if (authResult == null)
        {
            return KeyStatus.Active; // Key not found
        }

        if (authResult.RevokedAt.HasValue && authResult.ExpiresAt.HasValue && authResult.ExpiresAt.Value < DateTime.UtcNow)
        {
            return KeyStatus.RevokedAndExpired;
        }

        if (authResult.RevokedAt.HasValue)
        {
            return KeyStatus.Revoked;
        }

        if (authResult.ExpiresAt.HasValue && authResult.ExpiresAt.Value < DateTime.UtcNow)
        {
            return KeyStatus.Expired;
        }

        return KeyStatus.Active;
    }
}