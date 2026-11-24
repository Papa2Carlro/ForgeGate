using ForgeGate.Application.Providers;
using ForgeGate.Domain.Providers;

namespace ForgeGate.Api.Hosting;

/// <summary>
/// Optional background discovery against provider catalog endpoints (outbound HTTP).
/// Off by default (<c>Catalog:IngestionEnabled</c>). Failures are logged per provider and never crash the host.
/// </summary>
public sealed class CatalogIngestionHostedService : BackgroundService
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CatalogIngestionHostedService> _logger;
    private readonly TimeSpan _interval;
    private readonly IReadOnlyList<string> _providers;
    private readonly bool _runOnStartup;

    public CatalogIngestionHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<CatalogIngestionHostedService> logger,
        IReadOnlyList<string> providers,
        TimeSpan? interval = null,
        bool runOnStartup = true)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _providers = providers?.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.Ordinal).ToList()
            ?? throw new ArgumentNullException(nameof(providers));
        _runOnStartup = runOnStartup;

        var effective = interval ?? DefaultInterval;
        if (effective <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), effective, "Interval must be positive.");
        _interval = effective;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_runOnStartup)
            await RunOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(_interval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            await RunOnceAsync(stoppingToken);
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        if (_providers.Count == 0)
        {
            _logger.LogDebug("Catalog ingestion skipped: no providers configured.");
            return;
        }

        foreach (var providerId in _providers)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var ingestion = scope.ServiceProvider.GetRequiredService<IProviderCatalogIngestionService>();
                await ingestion.IngestAsync(ProviderId.From(providerId), cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("Catalog ingestion succeeded for provider {ProviderId}", providerId);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Catalog ingestion failed for provider {ProviderId}", providerId);
            }
        }
    }
}