using ForgeGate.Application.Providers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ForgeGate.IntegrationTests;

/// <summary>
/// Test host factory that keeps the real ForgeGate API key authentication scheme but backs it
/// with deterministic in-memory stores. Smoke tests that exercise routing and dispatch should
/// not depend on persisted credentials or a live database.
/// </summary>
public sealed class AuthenticatedForgeGateFactory : WebApplicationFactory<Program>
{
    private const string TenantId = "tenant-integration-test";
    private const string UserId = "user-integration-test";

    private readonly InMemoryApiKeyStore _apiKeyStore = new();
    private readonly InMemoryTenantStore _tenantStore = new();

    public AuthenticatedForgeGateFactory()
    {
        var (plaintextKey, keyDigest) = ApiKeyGenerator.GenerateApiKey();
        ApiKey = plaintextKey;
        _apiKeyStore.AddKey(TenantId, UserId, "integration-smoke", keyDigest);
        _tenantStore.SetActive(TenantId, true);
    }

    /// <summary>The plaintext key accepted by the in-memory store.</summary>
    public string ApiKey { get; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IApiKeyStore>();
            services.RemoveAll<IForgeGateTenantStore>();
            services.AddSingleton<IApiKeyStore>(_apiKeyStore);
            services.AddSingleton<IForgeGateTenantStore>(_tenantStore);
        });
    }
}

/// <summary>
/// Creates a test client that presents a key accepted by the in-memory authentication stores.
/// </summary>
public static class AuthenticatedClientExtensions
{
    public static HttpClient CreateAuthenticatedClient(
        this WebApplicationFactory<Program> factory,
        string apiKey)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
        return client;
    }
}

/// <summary>
/// Minimal in-memory API key store used only by integration smoke tests.
/// </summary>
public sealed class InMemoryApiKeyStore : IApiKeyStore
{
    private readonly Dictionary<string, ApiKeyAuthResult> _keys = new();

    public void AddKey(
        string tenantId,
        string createdByUserId,
        string name,
        string keyDigest,
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        string? keyId = null)
    {
        _keys[keyDigest] = new ApiKeyAuthResult
        {
            TenantId = tenantId,
            Id = keyId ?? Guid.NewGuid().ToString(),
            CreatedByUserId = createdByUserId,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = expiresAt,
            RevokedAt = revokedAt
        };
    }

    public Task<(string plaintextKey, string keyDigest)> CreateAsync(
        string tenantId,
        string createdByUserId,
        string name,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<ApiKeyAuthResult?> FindByDigestAsync(
        string keyDigest,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_keys.TryGetValue(keyDigest, out var result) ? result : null);

    public Task<IReadOnlyCollection<ApiKeyMetadata>> ListByTenantAsync(
        string tenantId,
        string actorUserId,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<bool> RevokeAsync(
        string tenantId,
        string keyId,
        string actorUserId,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public Task<KeyStatus> CheckStatusAsync(
        string keyDigest,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}

/// <summary>
/// Minimal in-memory tenant store used only by integration smoke tests.
/// </summary>
public sealed class InMemoryTenantStore : IForgeGateTenantStore
{
    private readonly Dictionary<string, bool> _tenantActiveStatus = new();

    public void SetActive(string tenantId, bool isActive)
        => _tenantActiveStatus[tenantId] = isActive;

    public Task<bool> IsTenantActiveAsync(
        string tenantId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(_tenantActiveStatus.TryGetValue(tenantId, out var isActive) && isActive);
}
