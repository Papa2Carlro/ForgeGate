using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Application.Tests.Providers;

public class XKiroCatalogDiscoveryTests
{
    private static HttpMessageHandler CreateMockHandler(string responseBody, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new MockHttpMessageHandler(responseBody, status);
    }

    private static HttpClient CreateClient(HttpMessageHandler handler)
    {
        return new HttpClient(handler) { BaseAddress = new Uri("https://api.xkiro.com/") };
    }

    [Fact]
    public async Task DiscoverAsync_SuccessfulResponse_ReturnsCatalogResponse()
    {
        var responseBody = @"{""object"":""list"",""data"":[{""id"":""minimax/minimax-m2.5:free"",""display_name"":""MiniMax M2.5 (Free)"",""access_tier"":""free"",""capabilities"":{""vision"":false,""tools"":true,""reasoning"":true}}]}";
        var handler = CreateMockHandler(responseBody);
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());

        var result = await catalog.DiscoverAsync(ProviderId.From("xkiro"));

        Assert.NotNull(result);
        Assert.Single(result.Entries);
        Assert.Equal("minimax/minimax-m2.5:free", result.Entries[0].NativeModelId);
        Assert.Equal("free", result.Entries[0].AccessTier);
        Assert.Equal("https://api.xkiro.com/v1/models", result.SourceEndpoint);
    }

    [Fact]
    public async Task DiscoverAsync_MultipleModels_CorrectCount()
    {
        var responseBody = @"{""object"":""list"",""data"":[{""id"":""m1"",""access_tier"":""free"",""capabilities"":{""vision"":false,""tools"":false,""reasoning"":false}},{""id"":""m2"",""access_tier"":""paid"",""capabilities"":{""vision"":true,""tools"":true,""reasoning"":false}}]}";
        var handler = CreateMockHandler(responseBody);
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());

        var result = await catalog.DiscoverAsync(ProviderId.From("xkiro"));
        Assert.Equal(2, result.Entries.Count);
    }

    [Fact]
    public async Task DiscoverAsync_NativeModelId_PreservedExactly()
    {
        var nativeId = "qwen/qwen3.8-max:free";
        var responseBody = $@"{{""object"":""list"",""data"":[{{""id"":""{nativeId}"",""access_tier"":""free"",""capabilities"":{{""vision"":true,""tools"":true,""reasoning"":true}}}}]}}";
        var handler = CreateMockHandler(responseBody);
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());

        var result = await catalog.DiscoverAsync(ProviderId.From("xkiro"));
        Assert.Equal(nativeId, result.Entries[0].NativeModelId);
    }

    [Fact]
    public async Task DiscoverAsync_LogicalModelAlias_NullWhenNotPresent()
    {
        var responseBody = @"{""object"":""list"",""data"":[{""id"":""m1"",""access_tier"":""free"",""capabilities"":{""vision"":false,""tools"":false,""reasoning"":false}}]}";
        var handler = CreateMockHandler(responseBody);
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());

        var result = await catalog.DiscoverAsync(ProviderId.From("xkiro"));
        Assert.Null(result.Entries[0].LogicalModelAlias);
    }

    [Fact]
    public async Task DiscoverAsync_AccessTierAndCapabilities_Mapped()
    {
        var responseBody = @"{""object"":""list"",""data"":[{""id"":""m1"",""access_tier"":""premium"",""capabilities"":{""vision"":true,""tools"":true,""reasoning"":true}}]}";
        var handler = CreateMockHandler(responseBody);
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());

        var result = await catalog.DiscoverAsync(ProviderId.From("xkiro"));
        Assert.Equal("premium", result.Entries[0].AccessTier);
        Assert.Equal(ModelCapability.Tools, result.Entries[0].Capabilities);
    }

    [Fact]
    public async Task DiscoverAsync_BearerAuth_HeaderSent()
    {
        var handler = new AuthCaptureHandler(@"{""object"":""list"",""data"":[]}");
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());
        await catalog.DiscoverAsync(ProviderId.From("xkiro"));
        Assert.NotNull(handler.CapturedAuth);
        Assert.StartsWith("Bearer ", handler.CapturedAuth);
    }

    [Fact]
    public async Task DiscoverAsync_NonSuccessHttp_Throws()
    {
        var handler = CreateMockHandler("{}", HttpStatusCode.InternalServerError);
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());
        await Assert.ThrowsAsync<HttpRequestException>(() => catalog.DiscoverAsync(ProviderId.From("xkiro")));
    }

    [Fact]
    public async Task DiscoverAsync_MalformedJson_Throws()
    {
        var handler = CreateMockHandler("not json");
        var client = CreateClient(handler);
        var catalog = new ForgeGate.Infrastructure.Providers.XKiro.XKiroProviderCatalog(client, CreateMockConfiguration());
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() => catalog.DiscoverAsync(ProviderId.From("xkiro")));
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _body;
        private readonly HttpStatusCode _status;
        public MockHttpMessageHandler(string body, HttpStatusCode status = HttpStatusCode.OK)
        {
            _body = body;
            _status = status;
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_body, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private class AuthCaptureHandler : HttpMessageHandler
    {
        private readonly string _body;
        public string? CapturedAuth { get; private set; }
        public AuthCaptureHandler(string body) => _body = body;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CapturedAuth = request.Headers.Authorization?.ToString();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_body, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }

    private static IConfiguration CreateMockConfiguration()
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["XKiro:Endpoint"] = "https://api.xkiro.com/v1/models",
            ["XKiro:ApiKey"] = "test-key"
        });
        return builder.Build();
    }
}
