using ForgeGate.Application.Providers;

namespace ForgeGate.Application.Providers;

public class RetentionService : IRetentionService
{
    private readonly IActivityStore _activityStore;

    public RetentionService(IActivityStore activityStore)
    {
        _activityStore = activityStore ?? throw new ArgumentNullException(nameof(activityStore));
    }

    public async Task CleanupAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = DateTimeOffset.UtcNow.AddDays(-365);
        await _activityStore.DeleteOlderThanAsync(cutoff, cancellationToken);
    }
}
