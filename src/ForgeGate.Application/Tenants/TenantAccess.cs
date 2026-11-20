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

    /// <summary>Max chat requests started within any sliding 60-second window. Null = unbounded; otherwise must be &gt;= 1.</summary>
    public int? RequestsPerMinute { get; init; }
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
            if (policy.RequestsPerMinute is < 1)
                throw new ArgumentOutOfRangeException(
                    nameof(policies), $"Tenant '{tenant}': RequestsPerMinute must be >= 1 when set.");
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
    ConcurrencyLimited,
    RateLimited
}

public sealed class TenantAccessResult : IDisposable
{
    private Action? _release;

    private TenantAccessResult(
        TenantAccessStatus status, Action? release, TimeSpan? retryAfter = null, int? rateRemaining = null)
    {
        Status = status;
        _release = release;
        RetryAfter = retryAfter;
        RateLimitRemaining = rateRemaining;
    }

    /// <summary>Requests left in the current rate window after this one. Null when no rate limit applies.</summary>
    public int? RateLimitRemaining { get; }

    /// <summary>When a rate-limited caller may retry. Null when unknown or not applicable.</summary>
    public TimeSpan? RetryAfter { get; }

    public TenantAccessStatus Status { get; }
    public bool IsAllowed => Status == TenantAccessStatus.Allowed;

    public static TenantAccessResult Allowed(Action? release = null, int? rateRemaining = null)
        => new(TenantAccessStatus.Allowed, release, null, rateRemaining);
    public static TenantAccessResult Denied(TenantAccessStatus status, TimeSpan? retryAfter = null, int? rateRemaining = null)
        => new(status, null, retryAfter, rateRemaining);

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
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(1);

    private readonly ITenantPolicyProvider _policies;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, int> _inFlight = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Queue<DateTimeOffset>> _starts = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public InMemoryTenantAccessGate(ITenantPolicyProvider policies, TimeProvider? time = null)
    {
        _policies = policies ?? throw new ArgumentNullException(nameof(policies));
        _time = time ?? TimeProvider.System;
    }

    public TenantAccessResult TryEnter(string? tenantId, string requestedModel)
    {
        // Authentication guarantees a tenant claim; without one there is nothing to restrict.
        if (string.IsNullOrEmpty(tenantId))
            return TenantAccessResult.Allowed();

        var policy = _policies.Get(tenantId);

        if (policy.AllowedModels != null && !policy.AllowedModels.Contains(requestedModel))
            return TenantAccessResult.Denied(TenantAccessStatus.ModelNotAllowed);

        if (policy.MaxConcurrentRequests == null && policy.RequestsPerMinute == null)
            return TenantAccessResult.Allowed();

        int? rateRemaining = null;
        lock (_lock)
        {
            // Both checks pass before either counter changes: a denial never consumes budget.
            var current = 0;
            if (policy.MaxConcurrentRequests is int max)
            {
                _inFlight.TryGetValue(tenantId, out current);
                if (current >= max)
                    return TenantAccessResult.Denied(TenantAccessStatus.ConcurrencyLimited);
            }

            var now = _time.GetUtcNow();
            if (policy.RequestsPerMinute is int rpm)
            {
                if (!_starts.TryGetValue(tenantId, out var starts))
                    _starts[tenantId] = starts = new Queue<DateTimeOffset>();
                while (starts.Count > 0 && now - starts.Peek() >= RateWindow)
                    starts.Dequeue();
                if (starts.Count >= rpm)
                    return TenantAccessResult.Denied(
                        TenantAccessStatus.RateLimited, starts.Peek() + RateWindow - now, rateRemaining: 0);
                starts.Enqueue(now);
                rateRemaining = rpm - starts.Count;
            }

            if (policy.MaxConcurrentRequests != null)
            {
                _inFlight[tenantId] = current + 1;
            }
        }

        if (policy.MaxConcurrentRequests == null)
            return TenantAccessResult.Allowed(rateRemaining: rateRemaining);

        return TenantAccessResult.Allowed(rateRemaining: rateRemaining, release: () =>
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
