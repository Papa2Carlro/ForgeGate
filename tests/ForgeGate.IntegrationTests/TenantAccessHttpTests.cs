using System.Net;
using System.Text.Json;
using ForgeGate.Application.Chat;
using ForgeGate.Application.Chat.Providers;
using ForgeGate.Application.Tenants;
using ForgeGate.Application.Tests.Chat.TestDoubles;
using ForgeGate.Domain.Providers;
using ForgeGate.Infrastructure.Routing;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ForgeGate.IntegrationTests;

/// <summary>HTTP-level checks for the tenant allowlist/limits and /v1/models.</summary>
public class TenantAccessHttpTests : IClassFixture<AuthenticatedForgeGateFactory>
{
    private const string Tenant = "tenant-integration-test";
    private readonly AuthenticatedForgeGateFactory _factory;

    public TenantAccessHttpTests(AuthenticatedForgeGateFactory factory) => _factory = factory;

    private HttpClient CreateClient(TenantPolicy? policy)
    {
        var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddScoped<IProviderResolver>(_ => new FakeProviderResolver(
                new FakeChatCompletionProvider(new CanonicalChatResponse { Content = "ok" }),
                new FakeStreamingChatCompletionProvider()));

            var existing = services.Where(d => d.ServiceType == typeof(IConfigureOptions<RoutingConfiguration>)).ToList();
            foreach (var d in existing) services.Remove(d);
            services.AddOptions<RoutingConfiguration>().Configure(config =>
            {
                config.Routes = new List<ConfiguredRoute>
                {
                    Route("gpt-4"),
                    Route("claude"),
                    new ConfiguredRoute
                    {
                        RequestedModelAlias = "disabled",
                        ModelRoute = ModelRoute.FromIds(
                            ProviderId.From("openai"), LogicalModelId.From("disabled"), ModelRouteId.From("openai:disabled")),
                        Enabled = false
                    }
                };
            });

            if (policy != null)
            {
                services.RemoveAll<ITenantPolicyProvider>();
                services.AddSingleton<ITenantPolicyProvider>(new StaticTenantPolicyProvider(
                    new Dictionary<string, TenantPolicy> { [Tenant] = policy }));
            }
        }));
        return factory.CreateAuthenticatedClient(_factory.ApiKey);
    }

    private static ConfiguredRoute Route(string model) => new()
    {
        RequestedModelAlias = model,
        ModelRoute = ModelRoute.FromIds(
            ProviderId.From("openai"), LogicalModelId.From(model), ModelRouteId.From($"openai:{model}")),
        Enabled = true
    };

    private static StringContent Chat(string model) => new(
        $$"""{"model":"{{model}}","messages":[{"role":"user","content":"hi"}]}""",
        System.Text.Encoding.UTF8, "application/json");

    private static async Task<string> Code(HttpResponseMessage r)
    {
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("error").GetProperty("code").GetString()!;
    }

    private static async Task<string[]> ModelIds(HttpClient client)
    {
        using var response = await client.GetAsync("/v1/models");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("list", doc.RootElement.GetProperty("object").GetString());
        return doc.RootElement.GetProperty("data").EnumerateArray()
            .Select(m => m.GetProperty("id").GetString()!).ToArray();
    }

    [Fact]
    public async Task Models_Unrestricted_ListsEnabledRoutesOnly()
    {
        var ids = await ModelIds(CreateClient(policy: null));
        Assert.Equal(new[] { "claude", "gpt-4" }, ids);
    }

    [Fact]
    public async Task Models_AreFilteredByTenantAllowlist()
    {
        var client = CreateClient(new TenantPolicy { AllowedModels = new HashSet<string> { "gpt-4" } });
        Assert.Equal(new[] { "gpt-4" }, await ModelIds(client));
    }

    [Fact]
    public async Task Models_RequiresAuthentication()
    {
        using var response = await _factory.CreateClient().GetAsync("/v1/models");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Chat_ModelOutsideAllowlist_Returns403()
    {
        var client = CreateClient(new TenantPolicy { AllowedModels = new HashSet<string> { "gpt-4" } });

        using var denied = await client.PostAsync("/v1/chat/completions", Chat("claude"));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("model_not_allowed", await Code(denied));

        using var allowed = await client.PostAsync("/v1/chat/completions", Chat("gpt-4"));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Chat_RateLimit_Returns429_OnSecondRequest()
    {
        var client = CreateClient(new TenantPolicy { RequestsPerMinute = 1 });

        using var first = await client.PostAsync("/v1/chat/completions", Chat("gpt-4"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("0", first.Headers.GetValues("X-RateLimit-Remaining").Single());
        Assert.False(string.IsNullOrWhiteSpace(first.Headers.GetValues("X-Request-Id").Single()));

        using var second = await client.PostAsync("/v1/chat/completions", Chat("gpt-4"));
        Assert.Equal((HttpStatusCode)429, second.StatusCode);
        Assert.Equal("tenant_rate_limited", await Code(second));
        Assert.Equal("0", second.Headers.GetValues("X-RateLimit-Remaining").Single());
        var retryAfter = int.Parse(second.Headers.GetValues("Retry-After").Single());
        Assert.InRange(retryAfter, 1, 60);
    }
}
