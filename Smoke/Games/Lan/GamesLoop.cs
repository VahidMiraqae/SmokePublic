using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Smoke.Games.Web;
using Smoke.Peers;

namespace Smoke.Games.Lan;

/// <summary>
/// Keeps the network games moving: housekeeping once a second, and our status to every peer whenever something
/// changed. Smoke's own discovery carries the announcements, so a change of status reaches the network as a hello
/// to the peers on the list rather than as a broadcast of our own.
/// </summary>
public sealed class GamesLoop(LanService lan, StateSignal signal, PeerDiscovery discovery, ILogger<GamesLoop> logger) : BackgroundService
{
    private static readonly TimeSpan AnnounceInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.WhenAll(TickAsync(stop), AnnounceAsync(stop));
    }

    private async Task TickAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            lan.Tick();
            // The lobby says why no peer turns up when Smoke cannot look for them at all, so a blocked UDP port
            // is visible instead of looking like an empty LAN.
            if (discovery.LastError is { } error && signal.DiscoveryError != error)
            {
                signal.DiscoveryError = error;
                signal.Notify();
            }
            try { await Task.Delay(1000, stop); } catch (OperationCanceledException) { }
        }
    }

    private async Task AnnounceAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await lan.AnnounceToPeersAsync(); }
            // A game service that stops would leave the games unsynced, so a failed round is logged and the loop goes on.
            catch (Exception e) when (!stop.IsCancellationRequested) { logger.LogError(e, "Could not tell the peers what this computer is up to."); }
            await signal.WaitForAnnouncementRequestAsync(AnnounceInterval, stop);
        }
    }
}
