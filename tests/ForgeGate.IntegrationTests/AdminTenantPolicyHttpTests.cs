using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ForgeGate.Application.Tenants;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ForgeGate.IntegrationTests;

public class AdminTenantPolicyHttpTests : IClassFixture<AuthenticatedForgeGateFactory>
{
    private const string AdminKey = "admin-secret-for-tests";
    private static readonly string AdminDigest =
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AdminKey))).ToLowerInvariant();

    private readonly AuthenticatedForgeGateFactory _factory;

    public AdminTenantPolicyHttpTests(AuthenticatedForgeGateFactory factory) => _factory = factory;

    private sealed class MemoryStore : ITenantPolicyStore
    {
        public readonly Dictionary<string, TenantPolicy> Items = new();
        public IReadOnlyDictionary<string, TenantPolicy> LoadAll() => new Dictionary<string, TenantPolicy>(Items);
        public Task<TenantPolicy?> GetAsync(string t, CancellationToken ct = default) => Task.FromResult(Items.GetValueOrDefault(t));
        public Task UpsertAsync(string t, TenantPolicy p, CancellationToken ct = default) { Items[t] = p; return Task.CompletedTask; }
        public Task<bool> DeleteAsync(string t, CancellationToken ct = default) => Task.FromResult(Items.Remove(t));
        public Task<IReadOnlyDictionary<string, TenantPolicy>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyDictionary<string, TenantPolicy>>(new Dictionary<string, TenantPolicy>(Items));
    }

    private HttpClient Client(string? adminDigest, bool withStore, string? bearer)
    {
        var factory = _factory.WithWebHostBuilder(b =>
        {
            if (adminDigest != null)
                b.UseSetting("Admin:ApiKeyDigest", adminDigest);
            b.ConfigureServices(s =>
            {
                if (!withStore) return;
                var store = new MemoryStore();
                s.RemoveAll<ITenantPolicyStore>();
                s.AddSingleton<ITenantPolicyStore>(store);
                // Same wiring as production with a database: stored policies layered over config, cache invalidated on write.
                var cached = new CachedTenantPolicyProvider(
                    new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy>()),
                    store.LoadAll, TimeSpan.FromMinutes(5));
                s.RemoveAll<ITenantPolicyProvider>();
                s.AddSingleton<ITenantPolicyProvider>(cached);
                s.AddSingleton<ITenantPolicyCache>(cached);
            });
        });
        var client = factory.CreateClient();
        if (bearer != null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return client;
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Admin_Disabled_WithoutConfiguredDigest_Returns401()
    {
        var client = Client(adminDigest: null, withStore: true, bearer: AdminKey);
        using var response = await client.GetAsync("/admin/v1/tenant-policies");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Admin_RejectsMissingWrongAndTenantKeys()
    {
        using var none = await Client(AdminDigest, true, null).GetAsync("/admin/v1/tenant-policies");
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);

        using var wrong = await Client(AdminDigest, true, "nope").GetAsync("/admin/v1/tenant-policies");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        using var tenantKey = await Client(AdminDigest, true, _factory.ApiKey).GetAsync("/admin/v1/tenant-policies");
        Assert.Equal(HttpStatusCode.Unauthorized, tenantKey.StatusCode);
    }

    [Fact]
    public async Task AdminKey_DoesNotWorkOnTenantEndpoints()
    {
        using var response = await Client(AdminDigest, true, AdminKey).GetAsync("/v1/models");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Admin_PutGetDelete_Cycle_AffectsTenantEndpointsImmediately()
    {
        // The tenant key must go through the same host, so use one factory for both clients.
        var factory = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Admin:ApiKeyDigest", AdminDigest);
            b.ConfigureServices(s =>
            {
                var store = new MemoryStore();
                s.RemoveAll<ITenantPolicyStore>();
                s.AddSingleton<ITenantPolicyStore>(store);
                var cached = new CachedTenantPolicyProvider(
                    new StaticTenantPolicyProvider(new Dictionary<string, TenantPolicy>()),
                    store.LoadAll, TimeSpan.FromMinutes(5));
                s.RemoveAll<ITenantPolicyProvider>();
                s.AddSingleton<ITenantPolicyProvider>(cached);
                s.AddSingleton<ITenantPolicyCache>(cached);
            });
        });
        var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminKey);
        var tenant = factory.CreateAuthenticatedClient(_factory.ApiKey);

        // Unrestricted before any policy.
        using (var before = await tenant.GetAsync("/v1/models"))
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        using (var put = await admin.PutAsync("/admin/v1/tenants/tenant-integration-test/policy",
                   Json("""{"allowed_models":["only-this"],"requests_per_minute":5}""")))
        {
            Assert.Equal(HttpStatusCode.OK, put.StatusCode);
            using var doc = JsonDocument.Parse(await put.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.GetProperty("stored").GetBoolean());
            Assert.Equal(5, doc.RootElement.GetProperty("requests_per_minute").GetInt32());
        }

        // Takes effect immediately (cache invalidated): chat for another model is now forbidden.
        using (var denied = await tenant.PostAsync("/v1/chat/completions",
                   Json("""{"model":"gpt-4","messages":[{"role":"user","content":"hi"}]}""")))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        using (var get = await admin.GetAsync("/admin/v1/tenants/tenant-integration-test/policy"))
        {
            using var doc = JsonDocument.Parse(await get.Content.ReadAsStringAsync());
            Assert.Equal("only-this", doc.RootElement.GetProperty("allowed_models")[0].GetString());
        }

        using (var list = await admin.GetAsync("/admin/v1/tenant-policies"))
        {
            using var doc = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            Assert.Equal(1, doc.RootElement.GetProperty("data").GetArrayLength());
        }

        using (var del = await admin.DeleteAsync("/admin/v1/tenants/tenant-integration-test/policy"))
            Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
        using (var delAgain = await admin.DeleteAsync("/admin/v1/tenants/tenant-integration-test/policy"))
            Assert.Equal(HttpStatusCode.NotFound, delAgain.StatusCode);

        // Back to unrestricted: the model passes the allowlist (routing may still fail, but never with 403).
        using var after = await tenant.PostAsync("/v1/chat/completions",
            Json("""{"model":"gpt-4","messages":[{"role":"user","content":"hi"}]}"""));
        Assert.NotEqual(HttpStatusCode.Forbidden, after.StatusCode);
    }

    [Theory]
    [InlineData("""{"requests_per_minute":0}""")]
    [InlineData("""{"max_concurrent_requests":-3}""")]
    [InlineData("""{"allowed_models":["ok"," "]}""")]
    public async Task Admin_Put_InvalidPolicy_Returns400(string body)
    {
        var admin = Client(AdminDigest, true, AdminKey);
        using var response = await admin.PutAsync("/admin/v1/tenants/t1/policy", Json(body));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("invalid_policy", doc.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Admin_WithoutDatabase_Returns503()
    {
        var admin = Client(AdminDigest, withStore: false, bearer: AdminKey);
        using var response = await admin.GetAsync("/admin/v1/tenant-policies");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
