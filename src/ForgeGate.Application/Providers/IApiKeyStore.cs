using System;
using System.Threading;
using System.Threading.Tasks;

namespace ForgeGate.Application.Providers;

/// <summary>
/// Result of internal authentication lookup by key digest.
/// Contains only the fields required to authenticate a key — never exposed through management endpoints.
/// </summary>
public sealed record ApiKeyAuthResult
{
    /// <summary>The tenant ID that owns this key.</summary>
    public string TenantId { get; init; } = default!;

    /// <summary>The stable key ID (from ApiKeyEntity.Id).</summary>
    public string Id { get; init; } = default!;

    /// <summary>The user ID that created this key.</summary>
    public string CreatedByUserId { get; init; } = default!;

    /// <summary>The date and time the key was created.</summary>
    public DateTime CreatedAt { get; init; }

    /// <summary>The date and time the key expires, or null if no expiration.</summary>
    public DateTime? ExpiresAt { get; init; }

    /// <summary>The date and time the key was revoked, or null if not revoked.</summary>
    public DateTime? RevokedAt { get; init; }
}

/// <summary>
/// Metadata about an API key returned to callers (never includes plaintext key or digest).
/// Safe for public consumption and management UI exposure.
/// </summary>
public sealed class ApiKeyMetadata
{
    /// <summary>The stable key ID (GUID string).</summary>
    public string Id { get; set; } = default!;

    /// <summary>The human-readable name of the key.</summary>
    public string Name { get; set; } = default!;

    /// <summary>Whether the key has been revoked.</summary>
    public bool IsRevoked { get; set; }

    /// <summary>Whether the key has expired.</summary>
    public bool IsExpired { get; set; }

    /// <summary>The date and time the key was created.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>The date and time the key expires, or null if no expiration.</summary>
    public DateTime? ExpiresAt { get; set; }
}

/// <summary>
/// Status of an API key indicating its operational state.
/// </summary>
public enum KeyStatus
{
    /// <summary>The key is active, not revoked, and not expired.</summary>
    Active,

    /// <summary>The key has been revoked.</summary>
    Revoked,

    /// <summary>The key has expired.</summary>
    Expired,

    /// <summary>The key is both revoked and expired.</summary>
    RevokedAndExpired
}

public interface IApiKeyStore
{
    /// <summary>
    /// Creates a new API key for a tenant.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="createdByUserId">The user identifier who created the key.</param>
    /// <param name="name">The human-readable key name (required, must be non-whitespace).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The plaintext API key (returned once on successful persistence).</returns>
    Task<(string plaintextKey, string keyDigest)> CreateAsync(
        string tenantId,
        string createdByUserId,
        string name,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists key metadata for a tenant, scoped to the tenant.
    /// Requires actorUserId; validates active user, active tenant and active membership.
    /// Owner/Admin/Member may list keys; cross-tenant access is rejected.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="actorUserId">The user ID performing the listing (must have active membership).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A collection of key metadata (name, creation, expiration, revocation status).</returns>
    Task<IReadOnlyCollection<ApiKeyMetadata>> ListByTenantAsync(
        string tenantId,
        string actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Internal authentication lookup by SHA-256 digest.
    /// Returns minimal fields required to authenticate the key.
    /// This operation is separate from tenant-management authorization.
    /// </summary>
    /// <param name="keyDigest">The SHA-256 digest of the API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The authentication result if found; otherwise null.</returns>
    Task<ApiKeyAuthResult?> FindByDigestAsync(
        string keyDigest,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes an API key belonging to a tenant using the stable key ID.
    /// Requires Owner/Admin membership for the acting user.
    /// The operation is idempotent — repeated revocation has no additional effect.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="keyId">The stable key ID (generated as GUID string).</param>
    /// <param name="actorUserId">The user ID performing the revocation.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the key was successfully revoked; false if not found or actor lacks permission.</returns>
    Task<bool> RevokeAsync(
        string tenantId,
        string keyId,
        string actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks expiration and revocation status for an API key.
    /// </summary>
    /// <param name="keyDigest">The SHA-256 digest of the API key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A status object indicating whether the key is active, expired, or revoked.</returns>
    Task<KeyStatus> CheckStatusAsync(
        string keyDigest,
        CancellationToken cancellationToken = default);
}