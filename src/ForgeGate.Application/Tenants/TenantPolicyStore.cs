namespace ForgeGate.Application.Tenants;

/// <summary>Persistent per-tenant policy overrides managed through the admin API.</summary>
public interface ITenantPolicyStore
{
    /// <summary>Synchronous bulk read used by the policy cache (small table).</summary>
    IReadOnlyDictionary<string, TenantPolicy> LoadAll();

    Task<TenantPolicy?> GetAsync(string tenantId, CancellationToken cancellationToken = default);
    Task UpsertAsync(string tenantId, TenantPolicy policy, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(string tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, TenantPolicy>> ListAsync(CancellationToken cancellationToken = default);
}

public sealed class TenantPolicyStoreUnavailableException : Exception
{
    public TenantPolicyStoreUnavailableException()
        : base("Tenant policy storage requires a configured database.") { }
}

/// <summary>Store used when no database is configured; every operation fails with a clear error.</summary>
public sealed class UnavailableTenantPolicyStore : ITenantPolicyStore
{
    public IReadOnlyDictionary<string, TenantPolicy> LoadAll() => throw new TenantPolicyStoreUnavailableException();
    public Task<TenantPolicy?> GetAsync(string tenantId, CancellationToken cancellationToken = default) => throw new TenantPolicyStoreUnavailableException();
    public Task UpsertAsync(string tenantId, TenantPolicy policy, CancellationToken cancellationToken = default) => throw new TenantPolicyStoreUnavailableException();
    public Task<bool> DeleteAsync(string tenantId, CancellationToken cancellationToken = default) => throw new TenantPolicyStoreUnavailableException();
    public Task<IReadOnlyDictionary<string, TenantPolicy>> ListAsync(CancellationToken cancellationToken = default) => throw new TenantPolicyStoreUnavailableException();
}

public static class TenantPolicyValidator
{
    public const int MaxTenantIdLength = 256;
    public const int MaxModels = 500;

    /// <summary>Returns an error message, or null when the policy is valid.</summary>
    public static string? Validate(string tenantId, TenantPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || tenantId.Length > MaxTenantIdLength)
            return $"tenantId must be 1-{MaxTenantIdLength} characters.";
        if (policy.MaxConcurrentRequests is < 1)
            return "max_concurrent_requests must be >= 1 when set.";
        if (policy.RequestsPerMinute is < 1)
            return "requests_per_minute must be >= 1 when set.";
        if (policy.AllowedModels != null)
        {
            if (policy.AllowedModels.Count > MaxModels)
                return $"allowed_models must not contain more than {MaxModels} entries.";
            if (policy.AllowedModels.Any(string.IsNullOrWhiteSpace))
                return "allowed_models must not contain blank entries.";
        }
        return null;
    }
}

public interface ITenantPolicyCache
{
    /// <summary>Drops the cached snapshot so the next lookup reloads from storage.</summary>
    void Invalidate();
}

/// <summary>
/// Layers stored overrides on top of a base provider (configuration). The stored table is cached
/// as one snapshot for <c>ttl</c>; a stale lookup reloads it synchronously (the table is small).
/// If a reload fails the previous snapshot stays in use and the reload is retried after the ttl.
/// </summary>
public sealed class CachedTenantPolicyProvider : ITenantPolicyProvider, ITenantPolicyCache
{
    private readonly ITenantPolicyProvider _fallback;
    private readonly Func<IReadOnlyDictionary<string, TenantPolicy>> _loader;
    private readonly TimeProvider _time;
    private readonly TimeSpan _ttl;
    private readonly Action<Exception>? _onLoadFailure;
    private readonly object _lock = new();

    private IReadOnlyDictionary<string, TenantPolicy> _snapshot = new Dictionary<string, TenantPolicy>();
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;

    public CachedTenantPolicyProvider(
        ITenantPolicyProvider fallback,
        Func<IReadOnlyDictionary<string, TenantPolicy>> loader,
        TimeSpan ttl,
        TimeProvider? time = null,
        Action<Exception>? onLoadFailure = null)
    {
        if (ttl <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ttl));
        _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _ttl = ttl;
        _time = time ?? TimeProvider.System;
        _onLoadFailure = onLoadFailure;
    }

    public TenantPolicy Get(string tenantId)
    {
        var snapshot = CurrentSnapshot();
        return snapshot.TryGetValue(tenantId, out var policy) ? policy : _fallback.Get(tenantId);
    }

    public void Invalidate()
    {
        lock (_lock) _loadedAt = DateTimeOffset.MinValue;
    }

    private IReadOnlyDictionary<string, TenantPolicy> CurrentSnapshot()
    {
        lock (_lock)
        {
            var now = _time.GetUtcNow();
            if (now - _loadedAt < _ttl)
                return _snapshot;

            try
            {
                _snapshot = _loader();
            }
            catch (Exception ex)
            {
                _onLoadFailure?.Invoke(ex);
            }
            _loadedAt = now; // on failure: keep the old snapshot and retry after the ttl
            return _snapshot;
        }
    }
}
