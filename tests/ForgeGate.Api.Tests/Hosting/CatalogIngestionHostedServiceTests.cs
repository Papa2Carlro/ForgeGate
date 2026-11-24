using ForgeGate.Api.Hosting;
using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ForgeGate.Api.Tests.Hosting;

public class CatalogIngestionHostedServiceTests
{
    private sealed class TrackingIngestion : IProviderCatalogIngestionService
    {
        public List<ProviderId> Calls { get; } = new();
        public Exception? ThrowFor { get; init; }

        public Task IngestAsync(ProviderId providerId, CancellationToken cancellationToken = default)
        {
            Calls.Add(providerId);
            if (ThrowFor != null && providerId.Value == "bad") throw ThrowFor;
            return Task.CompletedTask;
        }
    }

    private static (CatalogIngestionHostedService Svc, TrackingIngestion Ingestion) Create(
        string[] providers, TrackingIngestion? ingestion = null)
    {
        ingestion ??= new TrackingIngestion();
        var sc = new ServiceCollection();
        sc.AddScoped<IProviderCatalogIngestionService>(_ => ingestion);
        var provider = sc.BuildServiceProvider();
        var svc = new CatalogIngestionHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CatalogIngestionHostedService>.Instance,
            providers);
        return (svc, ingestion);
    }

    [Fact]
    public async Task RunOnce_IngestsEachProvider()
    {
        var (svc, ingestion) = Create(["xkiro", "xkiro", "openai"]);
        await svc.RunOnceAsync(CancellationToken.None);
        Assert.Equal(new[] { "xkiro", "openai" }, ingestion.Calls.Select(c => c.Value));
    }

    [Fact]
    public async Task RunOnce_LogsAndContinues_WhenOneProviderFails()
    {
        var ingestion = new TrackingIngestion { ThrowFor = new InvalidOperationException("upstream") };
        var (svc, track) = Create(["bad", "xkiro"], ingestion);
        await svc.RunOnceAsync(CancellationToken.None);
        Assert.Equal(2, track.Calls.Count);
    }
}