using ForgeGate.Application.Providers;

namespace ForgeGate.Application.Providers;

public interface IRetentionService
{
    Task CleanupAsync(CancellationToken cancellationToken = default);
}
