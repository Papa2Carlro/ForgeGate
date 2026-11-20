using ForgeGate.Application.Tenants;

namespace ForgeGate.Application.Tests.Tenants;

public class TenantAccessGateTests
{
    private static InMemoryTenantAccessGate Gate(string tenant, TenantPolicy policy) =>
        new(new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy> { [tenant] = policy }));

    [Fact]
    public void UnconfiguredTenant_IsUnrestricted()
    {
        var gate = Gate("t1", new TenantPolicy { MaxConcurrentRequests = 1 });
        using var a = gate.TryEnter("other", "any-model");
        using var b = gate.TryEnter("other", "any-model");
        Assert.True(a.IsAllowed);
        Assert.True(b.IsAllowed);
    }

    [Fact]
    public void MissingTenantClaim_IsAllowed()
    {
        var gate = Gate("t1", new TenantPolicy { AllowedModels = new HashSet<string> { "m" } });
        Assert.True(gate.TryEnter(null, "x").IsAllowed);
    }

    [Fact]
    public void Allowlist_DeniesModelsOutsideList_ExactMatch()
    {
        var gate = Gate("t1", new TenantPolicy { AllowedModels = new HashSet<string> { "gpt-4" } });
        Assert.True(gate.TryEnter("t1", "gpt-4").IsAllowed);
        Assert.Equal(TenantAccessStatus.ModelNotAllowed, gate.TryEnter("t1", "gpt-5").Status);
        Assert.Equal(TenantAccessStatus.ModelNotAllowed, gate.TryEnter("t1", "GPT-4").Status);
    }

    [Fact]
    public void EmptyAllowlist_DeniesEverything()
    {
        var gate = Gate("t1", new TenantPolicy { AllowedModels = new HashSet<string>() });
        Assert.Equal(TenantAccessStatus.ModelNotAllowed, gate.TryEnter("t1", "gpt-4").Status);
    }

    [Fact]
    public void Concurrency_LimitsInFlight_AndReleasesOnDispose()
    {
        var gate = Gate("t1", new TenantPolicy { MaxConcurrentRequests = 2 });
        var a = gate.TryEnter("t1", "m");
        var b = gate.TryEnter("t1", "m");
        Assert.True(a.IsAllowed && b.IsAllowed);
        Assert.Equal(TenantAccessStatus.ConcurrencyLimited, gate.TryEnter("t1", "m").Status);

        a.Dispose();
        using var c = gate.TryEnter("t1", "m");
        Assert.True(c.IsAllowed);
        b.Dispose();
    }

    [Fact]
    public void Dispose_IsIdempotent_AndDeniedDoesNotConsumeSlot()
    {
        var gate = Gate("t1", new TenantPolicy { MaxConcurrentRequests = 1 });
        var a = gate.TryEnter("t1", "m");
        a.Dispose();
        a.Dispose();

        using var b = gate.TryEnter("t1", "m");
        Assert.True(b.IsAllowed);
        Assert.Equal(TenantAccessStatus.ConcurrencyLimited, gate.TryEnter("t1", "m").Status);
    }

    [Fact]
    public void ModelDenied_DoesNotConsumeConcurrencySlot()
    {
        var gate = Gate("t1", new TenantPolicy
        {
            AllowedModels = new HashSet<string> { "m" },
            MaxConcurrentRequests = 1
        });
        Assert.Equal(TenantAccessStatus.ModelNotAllowed, gate.TryEnter("t1", "x").Status);
        Assert.True(gate.TryEnter("t1", "m").IsAllowed);
    }

    [Fact]
    public void Limits_AreIsolatedPerTenant()
    {
        var gate = new InMemoryTenantAccessGate(new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy>
        {
            ["a"] = new() { MaxConcurrentRequests = 1 },
            ["b"] = new() { MaxConcurrentRequests = 1 }
        }));
        using var a = gate.TryEnter("a", "m");
        using var b = gate.TryEnter("b", "m");
        Assert.True(a.IsAllowed && b.IsAllowed);
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static InMemoryTenantAccessGate RateGate(TenantPolicy policy, ManualTime time) =>
        new(new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy> { ["t1"] = policy }), time);

    [Fact]
    public void RateLimit_DeniesAfterLimit_AndRecoversAfterWindow()
    {
        var time = new ManualTime();
        var gate = RateGate(new TenantPolicy { RequestsPerMinute = 2 }, time);

        Assert.True(gate.TryEnter("t1", "m").IsAllowed);
        time.Now += TimeSpan.FromSeconds(30);
        Assert.True(gate.TryEnter("t1", "m").IsAllowed);
        var limited = gate.TryEnter("t1", "m");
        Assert.Equal(TenantAccessStatus.RateLimited, limited.Status);
        Assert.Equal(TimeSpan.FromSeconds(30), limited.RetryAfter); // oldest request leaves the window in 30s

        time.Now += TimeSpan.FromSeconds(31); // first request left the window
        Assert.True(gate.TryEnter("t1", "m").IsAllowed);
        Assert.Equal(TenantAccessStatus.RateLimited, gate.TryEnter("t1", "m").Status);
    }

    [Fact]
    public void RateLimit_IsPerTenant_AndDeniedRequestsDoNotCount()
    {
        var time = new ManualTime();
        var gate = new InMemoryTenantAccessGate(new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy>
        {
            ["a"] = new() { RequestsPerMinute = 1 },
            ["b"] = new() { RequestsPerMinute = 1 }
        }), time);

        Assert.True(gate.TryEnter("a", "m").IsAllowed);
        Assert.Equal(TenantAccessStatus.RateLimited, gate.TryEnter("a", "m").Status);
        Assert.True(gate.TryEnter("b", "m").IsAllowed);

        time.Now += TimeSpan.FromSeconds(60); // only the single accepted request counted
        Assert.True(gate.TryEnter("a", "m").IsAllowed);
    }

    [Fact]
    public void ConcurrencyDenial_DoesNotConsumeRateBudget()
    {
        var time = new ManualTime();
        var gate = RateGate(new TenantPolicy { MaxConcurrentRequests = 1, RequestsPerMinute = 2 }, time);

        var first = gate.TryEnter("t1", "m");
        Assert.True(first.IsAllowed);
        Assert.Equal(TenantAccessStatus.ConcurrencyLimited, gate.TryEnter("t1", "m").Status);
        first.Dispose();

        Assert.True(gate.TryEnter("t1", "m").IsAllowed); // 2nd accepted request, budget not burned by the denial
    }

    [Fact]
    public void RateLimitRemaining_CountsDown_AndIsNullWithoutRateLimit()
    {
        var time = new ManualTime();
        var gate = RateGate(new TenantPolicy { RequestsPerMinute = 3 }, time);
        Assert.Equal(2, gate.TryEnter("t1", "m").RateLimitRemaining);
        Assert.Equal(1, gate.TryEnter("t1", "m").RateLimitRemaining);
        Assert.Equal(0, gate.TryEnter("t1", "m").RateLimitRemaining);
        Assert.Equal(0, gate.TryEnter("t1", "m").RateLimitRemaining); // denied

        var unlimited = RateGate(new TenantPolicy { MaxConcurrentRequests = 5 }, time);
        Assert.Null(unlimited.TryEnter("t1", "m").RateLimitRemaining);
    }

    [Fact]
    public void InvalidRequestsPerMinute_FailsFast()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StaticTenantPolicyProvider(
            new Dictionary<string, TenantPolicy> { ["t"] = new() { RequestsPerMinute = 0 } }));
    }

    [Fact]
    public void InvalidMaxConcurrent_FailsFast()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StaticTenantPolicyProvider(
            new Dictionary<string, TenantPolicy> { ["t"] = new() { MaxConcurrentRequests = 0 } }));
    }
}
