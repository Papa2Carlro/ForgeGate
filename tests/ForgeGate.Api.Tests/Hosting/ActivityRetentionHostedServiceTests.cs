using ForgeGate.Api.Hosting;
using ForgeGate.Application.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ForgeGate.Api.Tests.Hosting;

public class ActivityRetentionHostedServiceTests
{
    private sealed class FakeRetention : IRetentionService
    {
        public int Calls { get; private set; }
        public Exception? ThrowOnCleanup { get; init; }

        public Task CleanupAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            if (ThrowOnCleanup != null) throw ThrowOnCleanup;
            return Task.CompletedTask;
        }
    }

    private static (ActivityRetentionHostedService, FakeRetention) Create(
        FakeRetention? retention = null, TimeSpan? interval = null)
    {
        retention ??= new FakeRetention();
        var provider = new ServiceCollection()
            .AddScoped<IRetentionService>(_ => retention)
            .BuildServiceProvider();
        var service = new ActivityRetentionHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ActivityRetentionHostedService>.Instance,
            interval);
        return (service, retention);
    }

    [Fact]
    public async Task RunOnce_InvokesCleanup_AndReturnsTrue()
    {
        var (service, retention) = Create();

        Assert.True(await service.RunOnceAsync(CancellationToken.None));
        Assert.Equal(1, retention.Calls);
    }

    [Fact]
    public async Task RunOnce_WhenCleanupFails_ReturnsFalse_DoesNotThrow()
    {
        var (service, retention) = Create(new FakeRetention { ThrowOnCleanup = new InvalidOperationException("db down") });

        Assert.False(await service.RunOnceAsync(CancellationToken.None));
        Assert.Equal(1, retention.Calls);
    }

    [Fact]
    public async Task RunOnce_WhenCancelled_Propagates()
    {
        var (service, _) = Create(new FakeRetention { ThrowOnCleanup = new OperationCanceledException() });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunOnceAsync(cts.Token));
    }

    [Fact]
    public async Task Service_RunsAtStartup_ThenOnInterval_AndStopsCleanly()
    {
        var (service, retention) = Create(interval: TimeSpan.FromMilliseconds(30));

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(300);
        await service.StopAsync(CancellationToken.None);

        var callsAtStop = retention.Calls;
        Assert.True(callsAtStop >= 2, $"expected startup + at least one tick, got {callsAtStop}");

        await Task.Delay(100);
        Assert.Equal(callsAtStop, retention.Calls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void NonPositiveInterval_Throws(int minutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Create(interval: TimeSpan.FromMinutes(minutes)));
    }
}
