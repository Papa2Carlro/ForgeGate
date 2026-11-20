using ForgeGate.Application.Tenants;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using ForgeGate.Infrastructure.Persistence.Stores;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Application.Tests.Tenants;

public class TenantUsageTests
{
    private static UsageGroup Attempt(string provider, string model, bool ok, int n, string? failure = null) =>
        new(ActivityType.ChatProviderAttempt, provider, ok, $"logical={model};native=x" + (failure != null ? $";failure={failure}" : ""), n);

    private static UsageGroup Guard(string detail, bool ok, int n) =>
        new(ActivityType.AgentGuardDecision, "p", ok, detail, n);

    [Fact]
    public void Summary_AggregatesAttemptsByModelProviderAndFailureCategory()
    {
        var s = UsageSummaryBuilder.Build(new[]
        {
            Attempt("openai", "gpt-4", true, 7),
            Attempt("openai", "gpt-4", false, 2, "Timeout"),
            Attempt("xkiro", "gpt-4", false, 1, "RateLimited"),
            Attempt("xkiro", "claude", true, 3),
            new UsageGroup(ActivityType.CatalogDiscovery, "openai", true, null, 99) // ignored
        });

        Assert.Equal(13, s.ProviderAttempts);
        Assert.Equal(10, s.SuccessfulAttempts);
        Assert.Equal(3, s.FailedAttempts);

        Assert.Equal(new[] { "gpt-4", "claude" }, s.ByModel.Select(b => b.Key));
        var gpt = s.ByModel[0];
        Assert.Equal((10, 3), (gpt.Attempts, gpt.Failures));

        Assert.Equal(2, s.ByProvider.Count);
        Assert.Equal(2, s.FailuresByCategory["Timeout"]);
        Assert.Equal(1, s.FailuresByCategory["RateLimited"]);
    }

    [Fact]
    public void Summary_CountsGuardDecisions()
    {
        var s = UsageSummaryBuilder.Build(new[]
        {
            Guard("decision=Allow;capability=FileRead", true, 5),
            Guard("decision=Deny;capability=FileRead", false, 2),
            Guard("decision=RequireHumanApproval;capability=FileDelete", false, 1),
            Guard("pipeline_failed;stage=Translation", false, 4)
        });

        Assert.Equal(new GuardUsage(5, 2, 1, 4), s.Guard);
        Assert.Equal(0, s.ProviderAttempts);
    }

    [Fact]
    public void Summary_Empty_IsAllZero()
    {
        var s = UsageSummaryBuilder.Build(Array.Empty<UsageGroup>());
        Assert.Equal(0, s.ProviderAttempts);
        Assert.Empty(s.ByModel);
        Assert.Empty(s.FailuresByCategory);
    }

    [Fact]
    public async Task Reader_FiltersByTenantAndPeriod_AndGroups()
    {
        var options = new DbContextOptionsBuilder<ForgeGateDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var t0 = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

        await using (var seed = new ForgeGateDbContext(options))
        {
            ActivityEventEntity E(string tenant, DateTimeOffset at, bool ok, string detail) => new()
            {
                Id = Guid.NewGuid().ToString(),
                OccurredAt = at,
                ActivityType = (int)ActivityType.ChatProviderAttempt,
                ProviderId = "openai",
                Success = ok,
                TenantId = tenant,
                Detail = detail
            };
            seed.ActivityEvents.AddRange(
                E("a", t0, true, "logical=m;native=n"),
                E("a", t0.AddMinutes(1), true, "logical=m;native=n"),
                E("a", t0.AddMinutes(2), false, "logical=m;native=n;failure=Timeout"),
                E("b", t0, true, "logical=m;native=n"),                  // other tenant
                E("a", t0.AddDays(-5), true, "logical=m;native=n"),      // before period
                E("a", t0.AddHours(1), true, "logical=m;native=n"));     // exactly 'to' is excluded
            await seed.SaveChangesAsync();
        }

        await using var db = new ForgeGateDbContext(options);
        var groups = await new ActivityUsageReader(db)
            .GetGroupsAsync("a", t0.AddMinutes(-1), t0.AddHours(1));
        var s = UsageSummaryBuilder.Build(groups);

        Assert.Equal(3, s.ProviderAttempts);
        Assert.Equal(2, s.SuccessfulAttempts);
        Assert.Equal(1, s.FailuresByCategory["Timeout"]);
    }
}
