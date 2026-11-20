using ForgeGate.Application.Tenants;
using ForgeGate.Domain.Providers;
using Microsoft.EntityFrameworkCore;

namespace ForgeGate.Infrastructure.Persistence.Stores;

public sealed class ActivityUsageReader : IActivityUsageReader
{
    private readonly ForgeGateDbContext _db;

    public ActivityUsageReader(ForgeGateDbContext db) => _db = db;

    public async Task<IReadOnlyList<UsageGroup>> GetGroupsAsync(
        string tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
    {
        var rows = await _db.ActivityEvents
            .AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.OccurredAt >= from && e.OccurredAt < to)
            .GroupBy(e => new { e.ActivityType, e.ProviderId, e.Success, e.Detail })
            .Select(g => new { g.Key.ActivityType, g.Key.ProviderId, g.Key.Success, g.Key.Detail, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new UsageGroup((ActivityType)r.ActivityType, r.ProviderId, r.Success, r.Detail, r.Count))
            .ToList();
    }
}
