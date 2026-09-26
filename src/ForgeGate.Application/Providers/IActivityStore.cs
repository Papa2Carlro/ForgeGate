using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Providers;

public interface IActivityStore
{
    Task AppendAsync(
        ActivityEvent activityEvent,
        CancellationToken cancellationToken = default);

    Task DeleteOlderThanAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default);
}
