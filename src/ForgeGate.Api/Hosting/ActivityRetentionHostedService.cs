using ForgeGate.Application.Providers;

namespace ForgeGate.Api.Hosting;

/// <summary>
/// Runs the activity-event retention cleanup (365-day policy, see <see cref="IRetentionService"/>)
/// once at startup and then on a fixed interval. Failures are logged and never crash the host.
/// </summary>
public sealed class ActivityRetentionHostedService : BackgroundService
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ActivityRetentionHostedService> _logger;
    private readonly TimeSpan _interval;

    public ActivityRetentionHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<ActivityRetentionHostedService> logger,
        TimeSpan? interval = null)
    {
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var effective = interval ?? DefaultInterval;
        if (effective <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval), effective, "Interval must be positive.");
        _interval = effective;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await WaitForNextTickAsync(timer, stoppingToken));
    }

    /// <summary>
    /// Executes a single cleanup pass. Returns false when it failed (error is logged).
    /// </summary>
    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var retention = scope.ServiceProvider.GetRequiredService<IRetentionService>();
            await retention.CleanupAsync(cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Activity retention cleanup failed; will retry on next interval.");
            return false;
        }
    }

    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken token)
    {
        try
        {
            return await timer.WaitForNextTickAsync(token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
