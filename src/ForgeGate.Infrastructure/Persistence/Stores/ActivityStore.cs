using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Persistence;
using ForgeGate.Infrastructure.Persistence.Entities;
using ForgeGate.Infrastructure.Persistence.Mapping;

namespace ForgeGate.Infrastructure.Persistence.Stores;

public class ActivityStore : IActivityStore
{
    private readonly ForgeGateDbContext _db;
    public ActivityStore(ForgeGateDbContext db) => _db = db;

    public async Task AppendAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default)
    {
        _db.ActivityEvents.Add(activityEvent.ToEntity());
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
    {
        var toDelete = _db.ActivityEvents
            .Where(e => e.OccurredAt < cutoff)
            .ToList();
        if (toDelete.Any())
        {
            _db.ActivityEvents.RemoveRange(toDelete);
            await _db.SaveChangesAsync(cancellationToken);
        }
    }
}
