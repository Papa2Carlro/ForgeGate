using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ForgeGate.Application.Bootstrap;
using ForgeGate.Application.Providers;
using ForgeGate.Infrastructure.Bootstrap;
using ForgeGate.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ForgeGate.IntegrationTests;

public class AdminTenantKeysHttpTests : IClassFixture<AuthenticatedForgeGateFactory>
{
    private const string Tenant = "tenant-integration-test";
    private const string AdminKey = "admin-keys-test";
    private static readonly string AdminDigest =
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(AdminKey)))
        .ToLowerInvariant();

    private readonly AuthenticatedForgeGateFactory _factory;

    public AdminTenantKeysHttpTests(AuthenticatedForgeGateFactory factory) => _factory = factory;

    private static void ConfigureInMemoryDatabase(IServiceCollection s)
    {
        const string dbName = "admin-keys-http-it";
        s.RemoveAll<DbContextOptions<ForgeGateDbContext>>();
        s.RemoveAll<ForgeGateDbContext>();
        s.AddDbContext<ForgeGateDbContext>(o => o.UseInMemoryDatabase(dbName));
        s.RemoveAll<IApiKeyStore>();
        s.AddScoped<IApiKeyStore, ForgeGate.Infrastructure.Providers.ApiKeyStore>();
        s.RemoveAll<IForgeGateTenantStore>();
        s.AddScoped<IForgeGateTenantStore, ForgeGate.Infrastructure.Providers.TenantStore>();
        s.RemoveAll<IAdminTenantKeys>();
        s.AddScoped<IAdminTenantKeys, AdminTenantKeys>();
        s.AddScoped<IForgeBootstrap, ForgeBootstrap>();
    }

    private async Task<(WebApplicationFactory<Program> Factory, HttpClient Admin)> CreateBootstrappedHostAsync()
    {
        var host = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Admin:ApiKeyDigest", AdminDigest);
            b.ConfigureTestServices(ConfigureInMemoryDatabase);
        });

        _ = host.CreateClient(); // start the host so ConfigureTestServices DbContext is active
        await using (var scope = host.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IForgeBootstrap>()
                .IssueTenantKeyAsync(Tenant, "owner@integration.local", "seed");

        var admin = host.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminKey);

        using (var warm = await admin.GetAsync($"/admin/v1/tenants/{Tenant}/keys"))
            Assert.Equal(HttpStatusCode.OK, warm.StatusCode);

        return (host, admin);
    }

    [Fact]
    public async Task Issue_List_Revoke_Cycle()
    {
        var (host, admin) = await CreateBootstrappedHostAsync();

        using var create = await admin.PostAsync(
            $"/admin/v1/tenants/{Tenant}/keys",
            new StringContent("""{"name":"cli-key"}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        using var created = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
        var keyId = created.RootElement.GetProperty("id").GetString()!;
        var plaintext = created.RootElement.GetProperty("api_key").GetString()!;
        Assert.StartsWith("fg_", plaintext);

        using var list = await admin.GetAsync($"/admin/v1/tenants/{Tenant}/keys");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using (var doc = JsonDocument.Parse(await list.Content.ReadAsStringAsync()))
            Assert.True(doc.RootElement.GetProperty("data").GetArrayLength() >= 2);

        var userClient = host.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", plaintext);
        using (var ok = await userClient.GetAsync("/v1/models"))
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        using var revoke = await admin.DeleteAsync($"/admin/v1/tenants/{Tenant}/keys/{keyId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);

        using var denied = await userClient.GetAsync("/v1/models");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }

    [Fact]
    public async Task Issue_WithoutOwner_Returns400()
    {
        var host = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Admin:ApiKeyDigest", AdminDigest);
            b.ConfigureTestServices(ConfigureInMemoryDatabase);
        });
        var admin = host.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", AdminKey);

        using var response = await admin.PostAsync(
            "/admin/v1/tenants/unknown-tenant/keys",
            new StringContent("""{"name":"xyz"}""", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}