using System.Threading;
using System.Threading.Tasks;

namespace ForgeGate.Application.Providers;

/// <summary>
/// Provides tenant activity status checks for API key authentication.
/// </summary>
public interface IForgeGateTenantStore
{
    /// <summary>
    /// Checks whether a tenant is active.
    /// </summary>
    /// <param name="tenantId">The tenant identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>true if the tenant is active; otherwise, false.</returns>
    Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken cancellationToken = default);
}