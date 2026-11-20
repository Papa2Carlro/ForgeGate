namespace ForgeGate.Application.Tenants;

/// <summary>
/// Per-tenant access policy. Null members mean "unrestricted".
/// </summary>
public sealed record TenantPolicy
{
    public static readonly TenantPolicy Unrestricted = new();

    /// <summary>Allowed logical model ids (exact match). Null = every model.</summary>
    public IReadOnlySet<string>? AllowedModels { get; init; }

    /// <summary>Max in-flight chat requests for the tenant. Null = unbounded; otherwise must be &gt;= 1.</summary>
    public int? MaxConcurrentRequests { get; init; }
}

public interface ITenantPolicyProvider
{
    TenantPolicy Get(string tenantId);
}

/// <summary>Static policies keyed by tenant id. Tenants without an entry are unrestricted.</summary>
public sealed class StaticTenantPolicyProvider : ITenantPolicyProvider
{
    private readonly Dictionary<string, TenantPolicy> _policies;

    public StaticTenantPolicyProvider(IReadOnlyDictionary<string, TenantPolicy> policies)
    {
        ArgumentNullException.ThrowIfNull(policies);
        foreach (var (tenant, policy) in policies)
        {
            if (policy.MaxConcurrentRequests is < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(policies), $"Tenant '{tenant}': MaxConcurrentRequests must be >= 1 when set.");
        }
        _policies = new Dictionary<string, TenantPolicy>(policies, StringComparer.Ordinal);
    }

    public TenantPolicy Get(string tenantId)
        => _policies.TryGetValue(tenantId, out var policy) ? policy : TenantPolicy.Unrestricted;
}

public enum TenantAccessStatus
{
    Allowed,
    ModelNotAllowed,
    ConcurrencyLimited
}

public sealed class TenantAccessResult : IDisposable
{
    private Action? _release;

    private TenantAccessResult(TenantAccessStatus status, Action? release)
    {
        Status = status;
        _release = release;
    }

    public TenantAccessStatus Status { get; }
    public bool IsAllowed => Status == TenantAccessStatus.Allowed;

    public static TenantAccessResult Allowed(Action? release = null) => new(TenantAccessStatus.Allowed, release);
    public static TenantAccessResult Denied(TenantAccessStatus status) => new(status, null);

    /// <summary>Releases the concurrency slot (idempotent).</summary>
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
}

public interface ITenantAccessGate
{
    /// <summary>Checks the tenant's model allowlist and reserves a concurrency slot. Dispose the result when the request ends.</summary>
    TenantAccessResult TryEnter(string? tenantId, string requestedModel);
}

/// <summary>In-process gate. Counters reset on restart and are not shared between instances.</summary>
public sealed class InMemoryTenantAccessGate : ITenantAccessGate
{
    private readonly ITenantPolicyProvider _policies;
    private readonly Dictionary<string, int> _inFlight = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public InMemoryTenantAccessGate(ITenantPolicyProvider policies)
        => _policies = policies ?? throw new ArgumentNullException(nameof(policies));

    public TenantAccessResult TryEnter(string? tenantId, string requestedModel)
    {
        // Authentication guarantees a tenant claim; without one there is nothing to restrict.
        if (string.IsNullOrEmpty(tenantId))
            return TenantAccessResult.Allowed();

        var policy = _policies.Get(tenantId);

        if (policy.AllowedModels != null && !policy.AllowedModels.Contains(requestedModel))
            return TenantAccessResult.Denied(TenantAccessStatus.ModelNotAllowed);

        if (policy.MaxConcurrentRequests is not int max)
            return TenantAccessResult.Allowed();

        lock (_lock)
        {
            _inFlight.TryGetValue(tenantId, out var current);
            if (current >= max)
                return TenantAccessResult.Denied(TenantAccessStatus.ConcurrencyLimited);
            _inFlight[tenantId] = current + 1;
        }

        return TenantAccessResult.Allowed(() =>
        {
            lock (_lock)
            {
                if (_inFlight.TryGetValue(tenantId, out var n))
                {
                    if (n <= 1) _inFlight.Remove(tenantId);
                    else _inFlight[tenantId] = n - 1;
                }
            }
        });
    }
}
