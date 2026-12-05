using Microsoft.Extensions.Hosting;

namespace Smoke.Sync;

/// <summary>Runs the data sync when Smoke starts and then every few minutes. Does nothing until an account is connected and sections are chosen.</summary>
public sealed class SyncScheduler : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private readonly DataSync _sync;

    public SyncScheduler(DataSync sync) => _sync = sync;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        await _sync.SyncAsync();
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await _sync.SyncAsync();
    }
}
