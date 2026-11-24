using ForgeGate.Application.Providers;

namespace ForgeGate.Application.Bootstrap;

public sealed record IssuedApiKey(string KeyId, string PlaintextKey, string Name);

/// <summary>Operator-only key lifecycle. Uses the tenant's first Owner/Admin as the key creator for audit.</summary>
public interface IAdminTenantKeys
{
    Task<IssuedApiKey> IssueAsync(string tenantId, string name, CancellationToken cancellationToken = default);
    Task<IReadOnlyCollection<ApiKeyMetadata>> ListAsync(string tenantId, CancellationToken cancellationToken = default);
    Task<bool> RevokeAsync(string tenantId, string keyId, CancellationToken cancellationToken = default);
}

public sealed class UnavailableAdminTenantKeys : IAdminTenantKeys
{
    public Task<IssuedApiKey> IssueAsync(string tenantId, string name, CancellationToken cancellationToken = default)
        => throw new AdminTenantKeysUnavailableException();
    public Task<IReadOnlyCollection<ApiKeyMetadata>> ListAsync(string tenantId, CancellationToken cancellationToken = default)
        => throw new AdminTenantKeysUnavailableException();
    public Task<bool> RevokeAsync(string tenantId, string keyId, CancellationToken cancellationToken = default)
        => throw new AdminTenantKeysUnavailableException();
}

public sealed class AdminTenantKeysUnavailableException : Exception
{
    public AdminTenantKeysUnavailableException()
        : base("API key management requires a configured database.") { }
}