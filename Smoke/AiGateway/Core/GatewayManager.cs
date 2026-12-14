using System.Threading;
using Smoke.AiGateway.Models;
using Smoke.AiGateway.Services;
using Smoke.Data;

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

    /// <summary>
    /// Reads the gateway as a named account from now on. The password goes to Smoke's Vault, only the
    /// account name and the entry name go into the settings file, and one read proves the sign-in works -
    /// so this is what the page's Connect button does, and why it works on a PC with no SSH key.
    /// </summary>
    public async Task<(bool Ok, string? Error, SnapshotReader.SignIn SignIn)> ConnectAsync(string entry, string user, string? password)
    {
        entry = (entry ?? string.Empty).Trim();
        user = (user ?? string.Empty).Trim();
        if (entry.Length > 0)
        {
            if (string.IsNullOrWhiteSpace(user)) throw new ArgumentException("The account name is required.");
            VaultStore.UpsertByName(entry, user, $"ssh://{_settings.Host}:{_settings.Port}", VaultNotes,
                string.IsNullOrEmpty(password) ? null : password);
        }

        _settings.VaultEntry = entry;
        if (user.Length > 0) _settings.User = user;
        _store.Save(_settings);

        var (_, error) = await ReadOnceAsync();
        return (error is null, error, SnapshotReader.ResolveSignIn(_settings));
    }

    /// <summary>What the Vault entry is for, so it is recognisable on the Vault page too.</summary>
    private const string VaultNotes =
        "The account Smoke reads the AI gateway with. On the AI server it can run the snapshot script and nothing else.";

    /// <summary>Reads the gateway and returns what the page shows. On failure the last good view is kept with the error.</summary>
    public async Task<(GatewayView? View, string? Error)> RefreshAsync()
    {
        if (Interlocked.CompareExchange(ref _fetching, 1, 0) != 0) return (_view, _error);
        try { return await ReadOnceAsync(); }
        finally { Interlocked.Exchange(ref _fetching, 0); }
    }

    /// <summary>
    /// One real read, even if another one is already running. Connect uses this, so its answer is about
    /// the account that was just saved and not about a read that started before it.
    ///
    /// The error it returns is the one this read got, never <see cref="_error"/>: a second read that is
    /// still running may clear that field between here and the return, and then Connect would say that a
    /// wrong password worked.
    /// </summary>
    private async Task<(GatewayView? View, string? Error)> ReadOnceAsync()
    {
        var settings = _settings;
        var (snapshot, error) = await ReadSnapshotAsync(settings).ConfigureAwait(false);
        if (snapshot is null)
        {
            _error = error;
            return (_view, error);
        }

        try
        {
            _view = _builder.Build(snapshot, settings);
            _store.SaveOwners(_builder.Owners);
            _error = null;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            _error = error;
        }
        return (_view, error);
    }

    /// <summary>One snapshot, given up on after <see cref="FetchTimeout"/>. The read is cancelled rather
    /// than abandoned, so a server that stops answering closes its session instead of leaving it open
    /// under the next refresh. The reason is returned, not stored: who reads decides what to keep.</summary>
    private async Task<(Snapshot? Snapshot, string? Error)> ReadSnapshotAsync(GatewaySettings settings)
    {
        using var stop = new CancellationTokenSource(FetchTimeout);
        try
        {
            return (await Task.Run(() => SnapshotReader.Read(settings, _store, stop.Token), stop.Token).ConfigureAwait(false), null);
        }
        catch (Exception ex)
        {
            return (null, ex is OperationCanceledException or TimeoutException
                ? $"{settings.Host} did not answer within {(int)FetchTimeout.TotalSeconds} s."
                : ex.Message);
        }
    }

    /// <summary>What the page shows without touching the gateway: the last view, the history so far, and any error.</summary>
    public (GatewayView? View, string? Error) Current => (_view, _error);
}
