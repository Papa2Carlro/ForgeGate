using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Tenants;

/// <summary>Activity events of one tenant grouped by their non-unique dimensions.</summary>
public sealed record UsageGroup(ActivityType Type, string? ProviderId, bool Success, string? Detail, int Count);

public interface IActivityUsageReader
{
    Task<IReadOnlyList<UsageGroup>> GetGroupsAsync(
        string tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
}

/// <summary>Reader used when no database is configured: no history is available.</summary>
public sealed class EmptyActivityUsageReader : IActivityUsageReader
{
    public Task<IReadOnlyList<UsageGroup>> GetGroupsAsync(
        string tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<UsageGroup>>(Array.Empty<UsageGroup>());
}

public sealed record UsageBucket(string Key, int Attempts, int Failures);

public sealed record GuardUsage(int Allow, int Deny, int ApprovalRequired, int PipelineFailed);

/// <summary>
/// Tenant usage over a period. "Attempts" are provider calls: one chat request can produce several
/// (failover, correction rounds). Token usage is not tracked.
/// </summary>
public sealed record UsageSummary(
    int ProviderAttempts,
    int SuccessfulAttempts,
    int FailedAttempts,
    IReadOnlyList<UsageBucket> ByModel,
    IReadOnlyList<UsageBucket> ByProvider,
    IReadOnlyDictionary<string, int> FailuresByCategory,
    GuardUsage Guard);

public static class UsageSummaryBuilder
{
    public const string UnknownKey = "unknown";

    public static UsageSummary Build(IEnumerable<UsageGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);

        int attempts = 0, ok = 0, failed = 0;
        var byModel = new Dictionary<string, (int a, int f)>(StringComparer.Ordinal);
        var byProvider = new Dictionary<string, (int a, int f)>(StringComparer.Ordinal);
        var categories = new Dictionary<string, int>(StringComparer.Ordinal);
        int allow = 0, deny = 0, approval = 0, pipeline = 0;

        foreach (var g in groups)
        {
            var detail = ParseDetail(g.Detail);

            if (g.Type == ActivityType.ChatProviderAttempt)
            {
                attempts += g.Count;
                if (g.Success) ok += g.Count; else failed += g.Count;

                Add(byModel, detail.GetValueOrDefault("logical") ?? UnknownKey, g);
                Add(byProvider, g.ProviderId ?? UnknownKey, g);

                if (!g.Success)
                {
                    var category = detail.GetValueOrDefault("failure") ?? UnknownKey;
                    categories[category] = categories.GetValueOrDefault(category) + g.Count;
                }
            }
            else if (g.Type == ActivityType.AgentGuardDecision)
            {
                if (detail.ContainsKey("pipeline_failed")) pipeline += g.Count;
                else switch (detail.GetValueOrDefault("decision"))
                {
                    case "Allow": allow += g.Count; break;
                    case "Deny": deny += g.Count; break;
                    case "RequireHumanApproval": approval += g.Count; break;
                    default: pipeline += g.Count; break;
                }
            }
        }

        return new UsageSummary(
            attempts, ok, failed,
            ToBuckets(byModel), ToBuckets(byProvider),
            categories,
            new GuardUsage(allow, deny, approval, pipeline));
    }

    private static void Add(Dictionary<string, (int a, int f)> map, string key, UsageGroup g)
    {
        map.TryGetValue(key, out var cur);
        map[key] = (cur.a + g.Count, cur.f + (g.Success ? 0 : g.Count));
    }

    private static IReadOnlyList<UsageBucket> ToBuckets(Dictionary<string, (int a, int f)> map)
        => map.OrderByDescending(kv => kv.Value.a).ThenBy(kv => kv.Key, StringComparer.Ordinal)
              .Select(kv => new UsageBucket(kv.Key, kv.Value.a, kv.Value.f)).ToList();

    private static Dictionary<string, string> ParseDetail(string? detail)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(detail)) return result;
        foreach (var part in detail.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = part.IndexOf('=');
            if (i < 0) result[part] = string.Empty;
            else result[part[..i]] = part[(i + 1)..];
        }
        return result;
    }
}
