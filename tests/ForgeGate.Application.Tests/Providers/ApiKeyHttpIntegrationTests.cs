using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Providers;
using ForgeGate.Application.Chat.Streaming;
using ForgeGate.Infrastructure.Providers;
using ForgeGate.Infrastructure.Providers.OpenAICompatible;
using ForgeGate.Application.Tests.Chat.TestDoubles;

namespace ForgeGate.Application.Tests.Providers;

// Minimal in-memory API key store for tests.
internal class InMemoryApiKeyStore : ForgeGate.Application.Providers.IApiKeyStore
{
    private readonly Dictionary<string, ForgeGate.Application.Providers.ApiKeyAuthResult> _keys = new();

    public InMemoryApiKeyStore()
    {
    }

    public ForgeGate.Application.Providers.ApiKeyAuthResult AddKey(
        string tenantId,
        string createdByUserId,
        string name,
        string keyDigest,
        DateTime? expiresAt,
        DateTime? revokedAt,
        string? keyId = null)
    {
        var keyEntity = new ForgeGate.Application.Providers.ApiKeyAuthResult
        {
            TenantId = tenantId,
            Id = keyId ?? Guid.NewGuid().ToString(),
            CreatedByUserId = createdByUserId,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = expiresAt,
            RevokedAt = revokedAt
        };

        _keys[keyDigest] = keyEntity;
        return keyEntity;
    }

    public Task<(string plaintextKey, string keyDigest)> CreateAsync(
        string tenantId,
        string createdByUserId,
        string name,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<(string, string)>(( "fg_dummy", ""));
    }

    public Task<ForgeGate.Application.Providers.ApiKeyAuthResult?> FindByDigestAsync(string keyDigest, CancellationToken cancellationToken = default)
    {
        if (_keys.TryGetValue(keyDigest, out var result))
        {
            return Task.FromResult<ForgeGate.Application.Providers.ApiKeyAuthResult?>(result);
        }
        return Task.FromResult<ForgeGate.Application.Providers.ApiKeyAuthResult?>(null);
    }

    public Task<IReadOnlyCollection<ForgeGate.Application.Providers.ApiKeyMetadata>> ListByTenantAsync(string tenantId, string actorUserId, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public Task<bool> RevokeAsync(string tenantId, string keyId, string actorUserId, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    public Task<ForgeGate.Application.Providers.KeyStatus> CheckStatusAsync(string keyDigest, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}

// Minimal in-memory streaming chat completion provider for tests.
internal class MockStreamingChatCompletionProvider : ForgeGate.Application.Chat.Streaming.IStreamingChatCompletionProvider
{
    public Task<ForgeGate.Application.Chat.Streaming.StreamingExecutionOutcome> ExecuteStreamingAsync(
        ForgeGate.Domain.Providers.ModelRoute route,
        ForgeGate.Application.Chat.Streaming.StreamingChatRequest request,
        ForgeGate.Application.Chat.Streaming.StreamingBuffer buffer,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(ForgeGate.Application.Chat.Streaming.StreamingExecutionOutcome.Success(
            Array.Empty<string>(),
            isCommitted: false,
            route));
    }
}

// Minimal in-memory tenant store for tests.
internal class InMemoryTenantStore : ForgeGate.Application.Providers.IForgeGateTenantStore
{
    private readonly Dictionary<string, bool> _tenantActiveStatus = new();

    public InMemoryTenantStore()
    {
    }

    public void SetActive(string tenantId, bool isActive)
    {
        _tenantActiveStatus[tenantId] = isActive;
    }

    public Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        if (_tenantActiveStatus.TryGetValue(tenantId, out var isActive))
        {
            return Task.FromResult(isActive);
        }
        return Task.FromResult(false);
    }
}

// Test-only endpoints that expose the outcome of the real ForgeGateApiKey
// authentication scheme without changing production controllers or policies.
internal sealed class TestAuthProbeStartupFilter : IStartupFilter
{
    public const string AuthProbePath = "/test/auth-probe";
    public const string HumanManagementPath = "/test/human-management";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path.Equals(AuthProbePath))
                {
                    var authResult = await context.AuthenticateAsync("ForgeGateApiKey");
                    if (!authResult.Succeeded || authResult.Principal is null)
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return;
                    }

                    var principal = authResult.Principal;
                    context.Response.StatusCode = StatusCodes.Status200OK;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        authenticated = true,
                        tenantId = principal.FindFirst("ForgeGate:TenantId")?.Value,
                        keyId = principal.FindFirst("ForgeGate:KeyId")?.Value,
                        authType = principal.FindFirst("ForgeGate:AuthType")?.Value,
                        claims = principal.Claims.Select(c => new { c.Type, c.Value }).ToArray()
                    });
                    return;
                }

                if (context.Request.Path.Equals(HumanManagementPath))
                {
                    var authResult = await context.AuthenticateAsync("ForgeGateApiKey");
                    if (!authResult.Succeeded || authResult.Principal is null)
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return;
                    }

                    // Human-user management requires a human role. API-key principals
                    // must never carry one, so a valid key is authenticated but forbidden.
                    var principal = authResult.Principal;
                    if (!principal.IsInRole("Owner") && !principal.IsInRole("Admin"))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return;
                    }

                    context.Response.StatusCode = StatusCodes.Status200OK;
                    return;
                }

                await nextMiddleware();
            });

            next(app);
        };
    }
}

/// <summary>
/// HTTP integration tests for ForgeGate API key authentication pipeline.
/// Uses WebApplicationFactory to test the real ASP.NET Core middleware.
/// </summary>
public class ApiKeyHttpIntegrationTests
{
    // Helper method to create a factory with fake auth services
    private static WebApplicationFactory<global::Program> CreateFactory()
    {
        // Use the Program class from the ForgeGate.Api project.
        // The test project references ForgeGate.Api, so Program should be resolvable.
        // If compilation fails, ensure Program.cs has the public partial class declaration.
        // Register all required services for the tests to pass.
        return new WebApplicationFactory<global::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    // Don't remove existing services - just add the fake stores on top
                    // Add fake API key store (will override any existing registration)
                    services.AddSingleton<ForgeGate.Application.Providers.IApiKeyStore>(sp => new InMemoryApiKeyStore());

                    // Add fake tenant store (will override any existing registration)
                    services.AddSingleton<ForgeGate.Application.Providers.IForgeGateTenantStore>(sp => new InMemoryTenantStore());

                    // Substitute the required provider resolver with a test double.
                    services.AddSingleton<IProviderResolver>(new FakeProviderResolver(
                        streamingProvider: new MockStreamingChatCompletionProvider()));

                    // Test-only endpoints used to observe authentication results without
                    // invoking downstream chat execution.
                    services.AddSingleton<IStartupFilter, TestAuthProbeStartupFilter>();

                    // Authentication scheme is registered by the production Program.cs.
                    // Tests only override the store implementations and add test-only endpoints.
                    services.AddControllers();
                });
            });
    }

    private static (WebApplicationFactory<global::Program> Factory, InMemoryApiKeyStore KeyStore, InMemoryTenantStore TenantStore)
        CreateFactoryWithFakes()
    {
        var factory = CreateFactory();
        var keyStore = (InMemoryApiKeyStore)factory.Services.GetRequiredService<ForgeGate.Application.Providers.IApiKeyStore>();
        var tenantStore = (InMemoryTenantStore)factory.Services.GetRequiredService<ForgeGate.Application.Providers.IForgeGateTenantStore>();
        return (factory, keyStore, tenantStore);
    }

    private static HttpRequestMessage CreateAuthenticatedRequest(
        HttpMethod method,
        string path,
        string apiKey,
        string? jsonBody = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static string SeedActiveKey(
        InMemoryApiKeyStore keyStore,
        InMemoryTenantStore tenantStore,
        string tenantId = "test-tenant-1",
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        string? keyId = null)
    {
        var (plaintextKey, keyDigest) = ForgeGate.Application.Providers.ApiKeyGenerator.GenerateApiKey();
        keyStore.AddKey(tenantId, "test-user-1", "Test Key", keyDigest, expiresAt, revokedAt, keyId);
        tenantStore.SetActive(tenantId, true);
        return plaintextKey;
    }

    [Fact]
    public async Task MissingAuthorizationHeader_Returns401()
    {
        // Arrange
        var factory = CreateFactory();
        var client = factory.CreateClient();

        // Act - no authorization header
        var response = await client.PostAsync("/v1/chat/completions", null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task MalformedFgKey_Returns401()
    {
        // Arrange
        var factory = CreateFactory();
        var client = factory.CreateClient();

        // Act - Bearer header without fg_ prefix
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/chat/completions")
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            Headers = { Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "invalid-key") }
        };
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UnknownFgKey_Returns401()
    {
        // Arrange
        var (factory, _, tenantStore) = CreateFactoryWithFakes();
        tenantStore.SetActive("test-tenant-1", true);
        var (unknownKey, _) = ForgeGate.Application.Providers.ApiKeyGenerator.GenerateApiKey();
        using var client = factory.CreateClient();

        // Act - valid-format key that was never stored
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, unknownKey);
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RevokedKey_Returns401()
    {
        // Arrange
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var revokedKey = SeedActiveKey(keyStore, tenantStore, revokedAt: DateTime.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();

        // Act
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, revokedKey);
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ExpiredKey_Returns401()
    {
        // Arrange
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var expiredKey = SeedActiveKey(keyStore, tenantStore, expiresAt: DateTime.UtcNow.AddMinutes(-1));
        using var client = factory.CreateClient();

        // Act
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, expiredKey);
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InactiveTenant_Returns401()
    {
        // Arrange
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var (plaintextKey, keyDigest) = ForgeGate.Application.Providers.ApiKeyGenerator.GenerateApiKey();
        keyStore.AddKey("inactive-tenant", "test-user-1", "Inactive Tenant Key", keyDigest, null, null);
        tenantStore.SetActive("inactive-tenant", false);
        using var client = factory.CreateClient();

        // Act
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, plaintextKey);
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ValidKey_PassesAuthenticationAndAuthorization()
    {
        // Arrange
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var plaintextKey = SeedActiveKey(keyStore, tenantStore);
        using var client = factory.CreateClient();

        // Act - authentication is observed directly through the test-only probe,
        // not inferred from downstream chat execution.
        var probeRequest = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, plaintextKey);
        var probeResponse = await client.SendAsync(probeRequest);

        // The real authorized chat endpoint accepts the same credentials; the empty
        // body fails request validation with 400, which still proves authorization passed.
        var chatRequest = CreateAuthenticatedRequest(HttpMethod.Post, "/v1/chat/completions", plaintextKey, "{}");
        var chatResponse = await client.SendAsync(chatRequest);

        // Assert
        Assert.Equal(HttpStatusCode.OK, probeResponse.StatusCode);
        var payload = await ReadJsonAsync(probeResponse);
        Assert.True(payload.GetProperty("authenticated").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, chatResponse.StatusCode);
    }

    [Fact]
    public async Task ValidKey_ContainsCorrectTenantIdAndKeyIdClaims()
    {
        // Arrange
        const string expectedTenantId = "claims-tenant-42";
        const string expectedKeyId = "claims-key-42";
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var plaintextKey = SeedActiveKey(
            keyStore,
            tenantStore,
            tenantId: expectedTenantId,
            keyId: expectedKeyId);
        using var client = factory.CreateClient();

        // Act
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, plaintextKey);
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal(expectedTenantId, payload.GetProperty("tenantId").GetString());
        Assert.Equal(expectedKeyId, payload.GetProperty("keyId").GetString());
        Assert.Equal("ForgeGateApiKey", payload.GetProperty("authType").GetString());
    }

    [Fact]
    public async Task ValidKey_PrincipalContainsNoRoleClaimsOrSecretMaterial()
    {
        // Arrange
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var (plaintextKey, keyDigest) = ForgeGate.Application.Providers.ApiKeyGenerator.GenerateApiKey();
        keyStore.AddKey("claims-tenant-42", "test-user-1", "Test Key", keyDigest, null, null);
        tenantStore.SetActive("claims-tenant-42", true);
        using var client = factory.CreateClient();

        // Act
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.AuthProbePath, plaintextKey);
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        var claims = payload.GetProperty("claims").EnumerateArray().ToArray();

        Assert.DoesNotContain(claims, claim =>
            claim.TryGetProperty("type", out var typeElement) &&
            typeElement.GetString()?.Contains("role", StringComparison.OrdinalIgnoreCase) == true);

        Assert.DoesNotContain(claims, claim =>
            claim.TryGetProperty("value", out var valueElement) &&
            valueElement.GetString() is string value &&
            (value == plaintextKey || value == keyDigest));

        Assert.DoesNotContain(claims, claim =>
        {
            if (!claim.TryGetProperty("value", out var valueElement))
            {
                return false;
            }

            var value = valueElement.GetString();
            return value is not null &&
                   (value.Contains(plaintextKey, StringComparison.Ordinal) ||
                    value.Contains(keyDigest, StringComparison.Ordinal));
        });

        Assert.DoesNotContain(claims, claim =>
        {
            if (!claim.TryGetProperty("type", out var typeElement))
            {
                return false;
            }

            var type = typeElement.GetString();
            return type is not null &&
                   (type.EndsWith("/role", StringComparison.OrdinalIgnoreCase) ||
                    type.EndsWith("/roles", StringComparison.OrdinalIgnoreCase));
        });
    }

    [Fact]
    public async Task JWTTokenCannotSatisfyForgeGateApiKeyOnlyAuthorization()
    {
        // Arrange
        var (factory, _, tenantStore) = CreateFactoryWithFakes();
        tenantStore.SetActive("test-tenant-1", true);
        using var client = factory.CreateClient();

        // Act - send a JWT-shaped Bearer token; it has no fg_ prefix and must not
        // satisfy the ForgeGateApiKey scheme.
        const string jwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiJ1c2VyLTEifQ.signature";
        var request = CreateAuthenticatedRequest(HttpMethod.Post, "/v1/chat/completions", jwt, "{}");
        var response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ValidApiKey_DoesNotGainHumanUserManagementPermissions()
    {
        // Arrange
        var (factory, keyStore, tenantStore) = CreateFactoryWithFakes();
        var plaintextKey = SeedActiveKey(keyStore, tenantStore);
        using var client = factory.CreateClient();

        // Act - a valid API key authenticates, but a human-user management
        // permission check must still reject it.
        var request = CreateAuthenticatedRequest(HttpMethod.Get, TestAuthProbeStartupFilter.HumanManagementPath, plaintextKey);
        var response = await client.SendAsync(request);

        // Assert - authenticated (not 401) but forbidden (403)
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task HealthEndpoint_Returns200()
    {
        // Arrange
        var factory = CreateFactory();
        var client = factory.CreateClient();

        // Act - GET /health without authentication
        var response = await client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ChatCompletionsMissingAuth_Returns401()
    {
        // Arrange
        var factory = CreateFactory();
        var client = factory.CreateClient();

        // Act - POST /v1/chat/completions without Authorization header
        var response = await client.PostAsync("/v1/chat/completions", null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProductionConfiguration_RegistersForgeGateApiKeyScheme()
    {
        // Arrange - use the real production Program.cs without any test-time
        // authentication overrides. Run in Production so the check mirrors the
        // configuration verified by the production HTTP smoke run.
        using var factory = new WebApplicationFactory<global::Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production"));

        // Act
        var schemeProvider = factory.Services.GetRequiredService<IAuthenticationSchemeProvider>();
        var scheme = await schemeProvider.GetSchemeAsync("ForgeGateApiKey");

        // Assert
        Assert.NotNull(scheme);
        Assert.Equal("ForgeGateApiKey", scheme.Name);
        Assert.Equal(typeof(ForgeGate.Api.Providers.ForgeGateApiKeyAuthHandler), scheme.HandlerType);
    }

    [Fact]
    public void ProductionConfiguration_RegistersStreamingChatCompletionProvider()
    {
        // Arrange - use the real production Program.cs with no service overrides.
        // Development is used explicitly so ValidateOnBuild/ValidateScopes run and
        // any missing production registration fails host construction.
        using var factory = new WebApplicationFactory<global::Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Development"));

        using var scope1 = factory.Services.CreateScope();
        using var scope2 = factory.Services.CreateScope();

        // Act - resolve the provider resolver from two independent scopes.
        var first = scope1.ServiceProvider.GetRequiredService<IProviderResolver>();
        var second = scope1.ServiceProvider.GetRequiredService<IProviderResolver>();
        var other = scope2.ServiceProvider.GetRequiredService<IProviderResolver>();

        // Assert 1 & 2 - production DI resolves the real resolver implementation.
        Assert.IsType<ProviderResolver>(first);

        // Assert 3 & 4 - scoped lifetime: same instance inside a scope, different across scopes.
        Assert.Same(first, second);
        Assert.NotSame(first, other);

        // The resolver injects the real OpenAI streaming typed client; the unkeyed dispatch
        // interface must no longer be registered.
        Assert.NotNull(scope1.ServiceProvider.GetRequiredService<OpenAIStreamingChatCompletionProvider>());
        Assert.Null(scope1.ServiceProvider.GetService<ForgeGate.Application.Chat.Streaming.IStreamingChatCompletionProvider>());

        // Assert 5-7 - the production graph that consumes it also resolves.
        Assert.NotNull(scope1.ServiceProvider.GetRequiredService<ChatExecutionService>());
        Assert.NotNull(scope1.ServiceProvider.GetRequiredService<ForgeGate.Application.Chat.Execution.IChatCompletionOrchestrator>());
        Assert.NotNull(scope1.ServiceProvider.GetRequiredService<IStreamingChatCompletionOrchestrator>());
    }
}