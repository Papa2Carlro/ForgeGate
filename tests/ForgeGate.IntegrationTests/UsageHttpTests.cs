using System.Net;
using System.Text.Json;
using ForgeGate.Application.Tenants;
using ForgeGate.Domain.Providers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ForgeGate.IntegrationTests;

public class UsageHttpTests : IClassFixture<AuthenticatedForgeGateFactory>
{
    private readonly AuthenticatedForgeGateFactory _factory;

    public UsageHttpTests(AuthenticatedForgeGateFactory factory) => _factory = factory;

    private sealed class FakeReader : IActivityUsageReader
    {
        public string? Tenant;
        public DateTimeOffset From, To;

        public Task<IReadOnlyList<UsageGroup>> GetGroupsAsync(
            string tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default)
        {
            (Tenant, From, To) = (tenantId, from, to);
            return Task.FromResult<IReadOnlyList<UsageGroup>>(new[]
            {
                new UsageGroup(ActivityType.ChatProviderAttempt, "openai", true, "logical=gpt-4;native=n", 4),
                new UsageGroup(ActivityType.ChatProviderAttempt, "openai", false, "logical=gpt-4;native=n;failure=Timeout", 1),
                new UsageGroup(ActivityType.AgentGuardDecision, "openai", false, "decision=Deny;capability=FileRead", 2)
            });
        }
    }

    private (HttpClient, FakeReader) Create()
    {
        var reader = new FakeReader();
        var factory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IActivityUsageReader>();
            s.AddSingleton<IActivityUsageReader>(reader);
        }));
        return (factory.CreateAuthenticatedClient(_factory.ApiKey), reader);
    }

    [Fact]
    public async Task Usage_ReturnsSummary_ForAuthenticatedTenantOnly()
    {
        var (client, reader) = Create();

        using var response = await client.GetAsync("/v1/usage");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("tenant-integration-test", reader.Tenant);
        Assert.Equal(TimeSpan.FromHours(24), reader.To - reader.From);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Equal(5, root.GetProperty("provider_attempts").GetInt32());
        Assert.Equal(4, root.GetProperty("successful_attempts").GetInt32());
        Assert.Equal(1, root.GetProperty("failures_by_category").GetProperty("Timeout").GetInt32());
        Assert.Equal("gpt-4", root.GetProperty("by_model")[0].GetProperty("key").GetString());
        Assert.Equal(2, root.GetProperty("agent_guard").GetProperty("deny").GetInt32());
    }

    [Fact]
    public async Task Usage_IgnoresTenantFromQuery()
    {
        var (client, reader) = Create();
        using var response = await client.GetAsync("/v1/usage?tenantId=someone-else");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("tenant-integration-test", reader.Tenant);
    }

    [Theory]
    [InlineData("from=2026-03-02T00:00:00Z&to=2026-03-01T00:00:00Z", "invalid_period")]
    [InlineData("from=2025-01-01T00:00:00Z&to=2026-03-01T00:00:00Z", "period_too_long")]
    public async Task Usage_InvalidPeriod_Returns400(string query, string code)
    {
        var (client, _) = Create();
        using var response = await client.GetAsync($"/v1/usage?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, doc.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Usage_RequiresAuthentication()
    {
        using var response = await _factory.CreateClient().GetAsync("/v1/usage");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
