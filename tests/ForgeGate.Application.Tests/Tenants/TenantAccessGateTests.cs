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

    [Fact]
    public void InvalidMaxConcurrent_FailsFast()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StaticTenantPolicyProvider(
            new Dictionary<string, TenantPolicy> { ["t"] = new() { MaxConcurrentRequests = 0 } }));
    }
}
