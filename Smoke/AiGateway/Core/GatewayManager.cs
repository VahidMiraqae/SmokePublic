using System.Threading;
using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;

namespace Smoke.AiGateway.Core;

/// <summary>
/// The AI gateway section: the settings, the last snapshot that was read, and the tok/s history
/// the page draws. The page asks for a view; this reads the gateway over SSH and builds it.
///
/// Nothing runs on a timer here: the page decides when to refresh, so a closed page costs the
/// gateway nothing. A second refresh request while one is still running gets the previous view
/// instead of opening another SSH session.
/// </summary>
public sealed class GatewayManager
{
    /// <summary>A snapshot that takes longer than this is treated as unreachable: the page keeps its last view.</summary>
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(60);

    private readonly GatewaySettingsStore _store;
    private readonly GatewayViewBuilder _builder = new();

    private GatewaySettings _settings;
    private GatewayView? _view;
    private string? _error;
    private int _fetching;

    public GatewayManager(GatewaySettingsStore store)
    {
        _store = store;
        _settings = store.Load();
        _builder.RestoreOwners(_store.LoadOwners());
    }

    public GatewaySettings Settings => _settings;

    public void SaveSettings(GatewaySettings input)
    {
        _settings.ApplyFrom(input);
        _store.Save(_settings);
    }

    /// <summary>Reads the gateway and returns what the page shows. On failure the last good view is kept with the error.</summary>
    public async Task<(GatewayView? View, string? Error)> RefreshAsync()
    {
        if (Interlocked.CompareExchange(ref _fetching, 1, 0) != 0) return (_view, _error);
        try
        {
            var settings = _settings;
            var snapshot = await ReadSnapshotAsync(settings).ConfigureAwait(false);
            if (snapshot is null) return (_view, _error);

            try
            {
                _view = _builder.Build(snapshot, settings);
                _store.SaveOwners(_builder.Owners);
                _error = null;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
            }
            return (_view, _error);
        }
        finally { Interlocked.Exchange(ref _fetching, 0); }
    }

    /// <summary>One snapshot, given up on after <see cref="FetchTimeout"/>. The read is cancelled rather
    /// than abandoned, so a server that stops answering closes its session instead of leaving it open
    /// under the next refresh.</summary>
    private async Task<Snapshot?> ReadSnapshotAsync(GatewaySettings settings)
    {
        using var stop = new CancellationTokenSource(FetchTimeout);
        try
        {
            return await Task.Run(() => SnapshotReader.Read(settings, _store, stop.Token), stop.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _error = ex is OperationCanceledException or TimeoutException
                ? $"{settings.Host} did not answer within {(int)FetchTimeout.TotalSeconds} s."
                : ex.Message;
            return null;
        }
    }

    /// <summary>What the page shows without touching the gateway: the last view, the history so far, and any error.</summary>
    public (GatewayView? View, string? Error) Current => (_view, _error);
}
