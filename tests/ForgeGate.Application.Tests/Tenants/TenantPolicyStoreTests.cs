using ForgeGate.Application.Tenants;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Stores;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Application.Tests.Tenants;

public class TenantPolicyStoreTests
{
    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static StaticTenantPolicyProvider Fallback(string tenant, TenantPolicy policy) =>
        new(new Dictionary<string, TenantPolicy> { [tenant] = policy });

    [Fact]
    public void Cache_StoredPolicyOverridesFallback_PerTenant()
    {
        var provider = new CachedTenantPolicyProvider(
            Fallback("a", new TenantPolicy { RequestsPerMinute = 10 }),
            () => new Dictionary<string, TenantPolicy> { ["a"] = new() { RequestsPerMinute = 99 } },
            TimeSpan.FromSeconds(30));

        Assert.Equal(99, provider.Get("a").RequestsPerMinute);
        Assert.Same(TenantPolicy.Unrestricted, provider.Get("zzz"));
    }

    [Fact]
    public void Cache_UsesFallbackWhenNothingStored()
    {
        var provider = new CachedTenantPolicyProvider(
            Fallback("a", new TenantPolicy { RequestsPerMinute = 10 }),
            () => new Dictionary<string, TenantPolicy>(),
            TimeSpan.FromSeconds(30));
        Assert.Equal(10, provider.Get("a").RequestsPerMinute);
    }

    [Fact]
    public void Cache_ReloadsOnlyAfterTtl_OrInvalidate()
    {
        var time = new ManualTime();
        var loads = 0;
        var provider = new CachedTenantPolicyProvider(
            new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy>()),
            () => { loads++; return new Dictionary<string, TenantPolicy> { ["a"] = new() { RequestsPerMinute = loads } }; },
            TimeSpan.FromSeconds(30), time);

        Assert.Equal(1, provider.Get("a").RequestsPerMinute);
        Assert.Equal(1, provider.Get("a").RequestsPerMinute);
        Assert.Equal(1, loads);

        time.Now += TimeSpan.FromSeconds(31);
        Assert.Equal(2, provider.Get("a").RequestsPerMinute);

        provider.Invalidate();
        Assert.Equal(3, provider.Get("a").RequestsPerMinute);
    }

    [Fact]
    public void Cache_KeepsPreviousSnapshot_WhenReloadFails_AndRetriesAfterTtl()
    {
        var time = new ManualTime();
        var fail = false;
        var failures = 0;
        var calls = 0;
        var provider = new CachedTenantPolicyProvider(
            new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy>()),
            () =>
            {
                calls++;
                if (fail) throw new InvalidOperationException("db down");
                return new Dictionary<string, TenantPolicy> { ["a"] = new() { RequestsPerMinute = 5 } };
            },
            TimeSpan.FromSeconds(30), time, _ => failures++);

        Assert.Equal(5, provider.Get("a").RequestsPerMinute);

        fail = true;
        time.Now += TimeSpan.FromSeconds(31);
        Assert.Equal(5, provider.Get("a").RequestsPerMinute); // old snapshot kept
        Assert.Equal(1, failures);

        Assert.Equal(5, provider.Get("a").RequestsPerMinute); // no hammering within ttl
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Validator_RejectsInvalidPolicies()
    {
        Assert.Null(TenantPolicyValidator.Validate("t", new TenantPolicy()));
        Assert.Null(TenantPolicyValidator.Validate("t", new TenantPolicy { AllowedModels = new HashSet<string>() }));
        Assert.NotNull(TenantPolicyValidator.Validate("", new TenantPolicy()));
        Assert.NotNull(TenantPolicyValidator.Validate(new string('x', 257), new TenantPolicy()));
        Assert.NotNull(TenantPolicyValidator.Validate("t", new TenantPolicy { MaxConcurrentRequests = 0 }));
        Assert.NotNull(TenantPolicyValidator.Validate("t", new TenantPolicy { RequestsPerMinute = -1 }));
        Assert.NotNull(TenantPolicyValidator.Validate("t", new TenantPolicy { AllowedModels = new HashSet<string> { " " } }));
    }

    [Fact]
    public async Task Store_RoundTrips_UpdatesAndDeletes_PreservingNullVersusEmptyAllowlist()
    {
        var options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ForgeGateDbContext(options);
        var store = new TenantPolicyStore(db);

        Assert.Null(await store.GetAsync("a"));

        await store.UpsertAsync("a", new TenantPolicy
        {
            AllowedModels = new HashSet<string> { "gpt-4", "claude" },
            MaxConcurrentRequests = 2,
            RequestsPerMinute = 30
        });
        var stored = (await store.GetAsync("a"))!;
        Assert.Equal(new[] { "claude", "gpt-4" }, stored.AllowedModels!.OrderBy(x => x));
        Assert.Equal((2, 30), (stored.MaxConcurrentRequests, stored.RequestsPerMinute));

        await store.UpsertAsync("a", new TenantPolicy { AllowedModels = new HashSet<string>() });
        stored = (await store.GetAsync("a"))!;
        Assert.NotNull(stored.AllowedModels);
        Assert.Empty(stored.AllowedModels!);
        Assert.Null(stored.MaxConcurrentRequests);

        await store.UpsertAsync("b", new TenantPolicy());
        Assert.Null((await store.GetAsync("b"))!.AllowedModels);

        Assert.Equal(2, (await store.ListAsync()).Count);
        Assert.Equal(2, store.LoadAll().Count);

        Assert.True(await store.DeleteAsync("a"));
        Assert.False(await store.DeleteAsync("a"));
        Assert.Null(await store.GetAsync("a"));
    }
}
