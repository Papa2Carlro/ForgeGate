using Microsoft.AspNetCore.Mvc.Testing;

namespace ForgeGate.IntegrationTests;

public class MetricsEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
  private readonly WebApplicationFactory<Program> _factory;

  public MetricsEndpointTests(WebApplicationFactory<Program> factory) =>
    _factory = factory;

  [Fact]
  public async Task Metrics_Disabled_Returns404()
  {
    using var client = _factory.CreateClient();
    using var response = await client.GetAsync("/metrics");
    Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Metrics_Enabled_ReturnsPrometheusText()
  {
    var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(
      b => b.UseSetting("Observability:MetricsEnabled", "true"));
    using var client = factory.CreateClient();
    _ = await client.PostAsync("/v1/chat/completions", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));
    using var response = await client.GetAsync("/metrics");
    Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    var body = await response.Content.ReadAsStringAsync();
    Assert.Contains("forgegate", body, StringComparison.OrdinalIgnoreCase);
  }
}