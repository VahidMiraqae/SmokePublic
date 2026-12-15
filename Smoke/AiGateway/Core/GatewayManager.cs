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

    // The builder keeps the slot owners and the tok/s history between reads, and a refresh read can be
    // running while Connect reads as well, so only one read at a time may touch it.
    private readonly object _viewGate = new();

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
            var clash = ClashWithOtherEntry(entry, VaultStore.RevealByName(entry));
            if (clash != null) throw new InvalidOperationException(clash);
            VaultStore.UpsertByName(entry, user, $"ssh://{_settings.Host}:{_settings.Port}", VaultNotes,
                string.IsNullOrEmpty(password) ? null : password);
            _settings.SignInWithVault(entry, user);
        }
        else _settings.SignInWithKeys(user);
        _store.Save(_settings);

        var (_, error) = await ReadOnceAsync();
        return (error is null, error, SnapshotReader.ResolveSignIn(_settings));
    }

    /// <summary>
    /// An entry this section never wrote is not ours to rewrite: saving the account into an existing
    /// secret would leave that other secret's password under a new username, and the gateway would then
    /// offer it to another server.
    /// </summary>
    public static string? ClashWithOtherEntry(string entry, (string? Username, string? Secret, string? Url)? found)
    {
        if (found is null) return null;
        var url = found.Value.Url ?? "";
        if (url.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase)) return null;
        return $"'{entry}' is already a Vault entry" +
            (url.Length > 0 ? $" for {url}" : "") +
            ". Its password is not the gateway's: use the entry name 'AI gateway', or a new name of your own.";
    }

    /// <summary>What the Vault entry is for, so it is recognisable on the Vault page too.</summary>
    private const string VaultNotes =
        "The account Smoke reads the AI gateway with. On the AI server it can run the snapshot script and change the admission settings (operator IPs, shared cap), and nothing else.";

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
            lock (_viewGate)
            {
                _view = _builder.Build(snapshot, settings);
                _store.SaveOwners(_builder.Owners);
                _error = null;
            }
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

    /// <summary>The operator list on the server: show/add/rm through the one allowed command.</summary>
    public static readonly System.Text.RegularExpressions.Regex OperatorIp =
        new(@"^\d{1,3}(\.\d{1,3}){3}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static bool IsValidOperatorIp(string ip) =>
        OperatorIp.IsMatch(ip) && ip.Split('.').All(p => int.Parse(p) <= 255);

    // The shared cap is a bare count; the server repeats the range and refuses what haproxy would not take.
    public static bool IsValidSharedMax(int n) => n is >= 1 and <= 64;

    // One write command at a time from this process. The server's own file lock is what actually
    // keeps its read-modify-write safe; this is the same rule asked one level earlier, so a second
    // press never opens a second SSH session just to wait there.
    private static readonly SemaphoreSlim OpsGate = new(1, 1);

    /// <summary>
    /// Adds or removes one operator IP on the server and answers with the new list. The IP is
    /// validated here first because the command string is built from it; the server validates it
    /// again and refuses a change that haproxy would not take.
    /// </summary>
    public async Task<(string? Error, IReadOnlyList<string>? Operators)> UpdateOperatorsAsync(string action, string ip)
    {
        if (action != "add" && action != "rm")
            return ("the action is either add or rm.", null);
        ip = (ip ?? string.Empty).Trim();
        if (!IsValidOperatorIp(ip))
            return ($"'{ip}' is not an IPv4 address.", null);

        var settings = _settings;
        try
        {
            await OpsGate.WaitAsync().ConfigureAwait(false);
            string answer;
            try
            {
                answer = await Task.Run(() => SnapshotReader.RunCommand(settings, _store, $"ops {action} {ip}"))
                    .ConfigureAwait(false);
            }
            finally { OpsGate.Release(); }
            var (error, list, _) = ParseOpsAnswer(answer);
            if (error != null) return (error, null);
            // An answer that names no list at all is not the server saying the list is empty, so the
            // page keeps the list the server last reported.
            if (list != null)
            {
                lock (_viewGate)
                {
                    if (_view != null) _view = _view with { Operators = list };
                }
            }
            return (null, list);
        }
        catch (Exception ex)
        {
            return (ex.Message, null);
        }
    }

    /// <summary>
    /// Changes how many shared clients may hold an engine connection at once - the maxconn of the
    /// server line in haproxy's "backend gateway_shared". The server edits that one number, checks
    /// it with "haproxy -c" before reloading, and puts the old line back if anything refuses it.
    /// </summary>
    public async Task<(string? Error, int? SharedMax)> SetSharedMaxAsync(int n)
    {
        if (!IsValidSharedMax(n))
            return ("the shared count must stay between 1 and 64.", null);

        var settings = _settings;
        try
        {
            await OpsGate.WaitAsync().ConfigureAwait(false);
            string answer;
            try
            {
                answer = await Task.Run(() => SnapshotReader.RunCommand(settings, _store, $"ops max {n}"))
                    .ConfigureAwait(false);
            }
            finally { OpsGate.Release(); }
            var (error, _, shared) = ParseOpsAnswer(answer);
            if (error != null) return (error, null);
            if (shared == null) return ("the answer did not carry the new shared cap.", null);
            lock (_viewGate)
            {
                if (_view != null) _view = _view with { Queues = ApplySharedMax(_view.Queues, shared.Value) };
            }
            return (null, shared);
        }
        catch (Exception ex)
        {
            return (ex.Message, null);
        }
    }

    /// <summary>
    /// Puts the new cap into the shared backend's queue row, so the page shows it before the next
    /// snapshot confirms it from the socket itself. The same row-name rule as the page uses; a view
    /// without that row (no stats yet) simply keeps what it has.
    /// </summary>
    public static IReadOnlyList<GatewayQueue> ApplySharedMax(IReadOnlyList<GatewayQueue> queues, int n) =>
        queues
            .Select(q => q.Name.StartsWith("gateway_shared") ? q with { Limit = n } : q)
            .ToList();

    /// <summary>Parses an ops answer, or says honestly that the server printed something else.</summary>
    public static (string? Error, List<string>? Operators, int? SharedMax) ParseOpsAnswer(string answer)
    {
        try
        {
            return ParseOperatorAnswer(answer);
        }
        catch (System.Text.Json.JsonException)
        {
            var first = answer.Trim().Split('\n').FirstOrDefault() ?? "";
            if (first.Length > 120) first = first[..120] + "…";
            return ($"the gateway command answered something that is not its expected JSON: {first}", null, null);
        }
    }

    /// <summary>What the operator command answers: the list, the shared cap, and ok/error. On a
    /// refusal only the reason is adopted - the view keeps the last values the server itself reported.
    /// A missing or non-array <c>operators</c> is an unknown list (null), never an empty one.
    /// Throws JsonException for anything that is not the expected object, so the caller can say so.</summary>
    public static (string? Error, List<string>? Operators, int? SharedMax) ParseOperatorAnswer(string answer)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(answer);
        var root = doc.RootElement;
        if (root.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new System.Text.Json.JsonException("the answer is not a JSON object");
        var list = root.TryGetProperty("operators", out var o) && o.ValueKind == System.Text.Json.JsonValueKind.Array
            ? o.EnumerateArray().Select(x => x.GetString() ?? "").Where(s => s.Length > 0).ToList()
            : null;
        int? shared = root.TryGetProperty("sharedMax", out var m) && m.TryGetInt32(out var mv) ? mv : null;
        if (root.TryGetProperty("ok", out var okEl) && okEl.ValueKind == System.Text.Json.JsonValueKind.False)
        {
            var why = root.TryGetProperty("error", out var e) ? e.GetString() : null;
            return (why ?? "the server refused the change.", null, null);
        }
        return (null, list, shared);
    }

    /// <summary>What the page shows without touching the gateway: the last view, the history so far, and any error.</summary>
    public (GatewayView? View, string? Error) Current => (_view, _error);
}
