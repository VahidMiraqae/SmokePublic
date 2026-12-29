using System.Security.Cryptography;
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
    /// Signs in as the settings account from now on, the way <see cref="ConnectAsync"/> does for the
    /// reader: the password goes to Smoke's Vault, the account and entry names go into the settings
    /// file, and one real settings command proves the sign-in - so the page knows at once whether the
    /// account can actually change anything.
    /// </summary>
    public async Task<(bool Ok, string? Error, SnapshotReader.SignIn SignIn)> ConnectSettingsAsync(string entry, string user, string? password)
    {
        entry = (entry ?? string.Empty).Trim();
        user = (user ?? string.Empty).Trim();
        if (entry.Length > 0)
        {
            if (string.IsNullOrWhiteSpace(user)) throw new ArgumentException("The account name is required.");
            var clash = ClashWithOtherEntry(entry, VaultStore.RevealByName(entry), GatewaySettings.DefaultOpsVaultEntry);
            if (clash != null) throw new InvalidOperationException(clash);
            VaultStore.UpsertByName(entry, user, $"ssh://{_settings.Host}:{_settings.Port}", SettingsVaultNotes,
                string.IsNullOrEmpty(password) ? null : password);
            _settings.SignInWithSettingsVault(entry, user);
        }
        else _settings.SignInWithSettingsKeys(user);
        _store.Save(_settings);

        // The proof is a settings command, not a snapshot: the settings account is refused the snapshot
        // (only the reader may run it), so only `ops show` proves this account works.
        var settings = _settings;
        try
        {
            var answer = await Task.Run(() => SnapshotReader.RunCommand(settings, _store, "ops show")).ConfigureAwait(false);
            var (error, _, _) = ParseOpsAnswer(answer);
            return (error is null, error, SnapshotReader.ResolveSettingsSignIn(settings));
        }
        catch (Exception ex)
        {
            return (false, ex.Message, SnapshotReader.ResolveSettingsSignIn(settings));
        }
    }

    /// <summary>
    /// An entry this section never wrote is not ours to rewrite: saving the account into an existing
    /// secret would leave that other secret's password under a new username, and the gateway would then
    /// offer it to another server. <paramref name="ownEntry"/> names the entry this sign-in is meant to
    /// use, so the refusal points at the right one instead of the reader's.
    /// </summary>
    public static string? ClashWithOtherEntry(string entry, (string? Username, string? Secret, string? Url)? found,
        string? ownEntry = null)
    {
        if (found is null) return null;
        var url = found.Value.Url ?? "";
        if (url.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase)) return null;
        return $"'{entry}' is already a Vault entry" +
            (url.Length > 0 ? $" for {url}" : "") +
            $". Its password is not the gateway's: use the entry name '{ownEntry ?? GatewaySettings.DefaultVaultEntry}', or a new name of your own.";
    }

    /// <summary>What the reader Vault entry is for, so it is recognisable on the Vault page too.</summary>
    private const string VaultNotes =
        "The account Smoke reads the AI gateway with. On the AI server it can run the snapshot script and nothing else; the settings account in the ops entry does the writes.";

    /// <summary>What the settings Vault entry is for, so it is recognisable on the Vault page too.</summary>
    private const string SettingsVaultNotes =
        "The account Smoke changes the AI gateway settings with: admission (operator IPs, shared cap), the strata engine's flags, and the image service's unit. It cannot read the snapshot.";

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

    /// <summary>Runs one settings command as the settings account, one at a time. Every write goes
    /// through here so the gate and the sign-in cannot be forgotten by a new command.</summary>
    private async Task<string> RunSettingsCommandAsync(string command)
    {
        var settings = _settings;
        await OpsGate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => SnapshotReader.RunCommand(settings, _store, command)).ConfigureAwait(false);
        }
        finally { OpsGate.Release(); }
    }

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

        try
        {
            var answer = await RunSettingsCommandAsync($"ops {action} {ip}");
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

        try
        {
            var answer = await RunSettingsCommandAsync($"ops max {n}");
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

    // --- the strata engine: the launch flags of the text model, kept in the server's wrapper script ---

    // The server's whitelist, mirrored here so a bad value never opens an SSH session just to be
    // refused there. The server validates every value again and its answer is the one that counts.
    private static readonly System.Text.RegularExpressions.Regex StrataContextValue =
        new(@"^(32k|64k|128k|256k|\d{1,7})$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex StrataGpuValue =
        new(@"^\d{1,2}(,\d{1,2})*$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static bool IsValidStrataKey(string key) =>
        key is "context" or "parallel" or "kv" or "vision" or "thinking" or "kv-resident" or "gpu";

    public static bool IsValidStrataValue(string key, string value) => key switch
    {
        "context" => StrataContextValue.IsMatch(value),
        "parallel" => int.TryParse(value, out var n) && n is >= 1 and <= 32,
        "kv" => value is "int8" or "q4_0" or "k8v4" or "fp16",
        "vision" => value is "off" or "on" or "gpu" or "cpu",
        "thinking" => value is "on" or "off",
        "kv-resident" => int.TryParse(value, out var n) && n is >= 1 and <= 1048576,
        "gpu" => StrataGpuValue.IsMatch(value),
        _ => false,
    };

    /// <summary>Reads the strata service state and the launch flags the page edits.</summary>
    public async Task<(string? Error, StrataInfo? Info)> GetStrataAsync()
    {
        try { return ParseStrataAnswer(await RunSettingsCommandAsync("strata show")); }
        catch (Exception ex) { return (ex.Message, null); }
    }

    /// <summary>
    /// Changes one strata launch flag. The value is checked against the server's whitelist first -
    /// the command string is built from it, and a whitelisted value only holds characters that are
    /// safe to send unquoted - and the server validates it again. Nothing is restarted here: the
    /// answer says whether the change needs a restart, and the page asks before doing one.
    /// </summary>
    public async Task<(string? Error, StrataFlags? Flags, bool NeedsRestart, string? Note)> SetStrataAsync(string key, string value)
    {
        key = (key ?? string.Empty).Trim().ToLowerInvariant();
        value = (value ?? string.Empty).Trim();
        if (!IsValidStrataKey(key))
            return ($"'{key}' is not a strata setting.", null, false, null);
        if (!IsValidStrataValue(key, value))
            return ($"'{value}' is not a value the strata engine takes for {key}.", null, false, null);

        try { return ParseStrataSetAnswer(await RunSettingsCommandAsync($"strata set {key} {value}")); }
        catch (Exception ex) { return (ex.Message, null, false, null); }
    }

    /// <summary>
    /// Restarts the strata service so a changed flag takes effect. Only works while the service is
    /// active, and chat is down while the model loads - the page confirms before pressing this.
    /// </summary>
    public async Task<(string? Error, bool Restarting, string? Note)> RestartStrataAsync()
    {
        try { return ParseStrataRestartAnswer(await RunSettingsCommandAsync("strata restart")); }
        catch (Exception ex) { return (ex.Message, false, null); }
    }

    /// <summary>Reads the service state and the engine's own health report, for polling after a restart.</summary>
    public async Task<(string? Error, StrataStatus? Status)> GetStrataStatusAsync()
    {
        try { return ParseStrataStatusAnswer(await RunSettingsCommandAsync("strata status")); }
        catch (Exception ex) { return (ex.Message, null); }
    }

    // --- the image service: its unit is rendered whole on this PC and applied with a hash check ---

    /// <summary>Reads the image service state, the settings parsed out of its unit, and the model files on the server.</summary>
    public async Task<(string? Error, ImageGenInfo? Info)> GetImageGenAsync()
    {
        try { return ParseImageGenAnswer(await RunSettingsCommandAsync("imagegen show")); }
        catch (Exception ex) { return (ex.Message, null); }
    }

    /// <summary>
    /// Writes a new image service unit and applies it. The settings are validated here first, the
    /// unit is rendered whole on this PC, and it travels as base64 with its SHA-256: the server
    /// checks the hash, sanity-checks the unit, backs the old one up, and restores it if the service
    /// does not come up. Restarting the image service never interrupts chat.
    /// </summary>
    public async Task<(string? Error, ImageGenApply? Result)> ApplyImageGenAsync(ImageGenSettings requested)
    {
        var problems = requested.Validate();
        if (problems.Count > 0) return (string.Join("; ", problems), null);

        string unit;
        try { unit = ImageGenUnit.Render(requested); }
        catch (Exception ex) { return (ex.Message, null); }

        var bytes = new System.Text.UTF8Encoding(false).GetBytes(unit);
        var command = $"imagegen apply {Convert.ToBase64String(bytes)} {Convert.ToHexStringLower(SHA256.HashData(bytes))}";
        try { return ParseImageGenApplyAnswer(await RunSettingsCommandAsync(command)); }
        catch (Exception ex) { return (ex.Message, null); }
    }

    // --- what the settings commands answer ---

    /// <summary>The server's refusal reason when the answer says ok:false, or null when the command went through.</summary>
    private static string? Refusal(System.Text.Json.JsonElement root)
    {
        if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == System.Text.Json.JsonValueKind.False)
        {
            var why = root.TryGetProperty("error", out var e) ? e.GetString() : null;
            return string.IsNullOrWhiteSpace(why) ? "the server refused the command." : why;
        }
        return null;
    }

    /// <summary>The honest line for an answer that is not the expected JSON object: the first thing the server printed, trimmed.</summary>
    private static string NotJson(string answer)
    {
        var first = answer.Trim().Split('\n').FirstOrDefault() ?? "";
        if (first.Length > 120) first = first[..120] + "…";
        return $"the gateway command answered something that is not its expected JSON: {first}";
    }

    private static void RequireObject(System.Text.Json.JsonElement root)
    {
        if (root.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new System.Text.Json.JsonException("the answer is not a JSON object");
    }

    private static string? Text(System.Text.Json.JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == System.Text.Json.JsonValueKind.String ? el.GetString() : null;

    private static bool Flag(System.Text.Json.JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == System.Text.Json.JsonValueKind.True;

    private static int Count(System.Text.Json.JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == System.Text.Json.JsonValueKind.Number && el.TryGetInt32(out var v) ? v : 0;

    private static StrataFlags? ReadFlags(System.Text.Json.JsonElement root)
    {
        if (!root.TryGetProperty("flags", out var f) || f.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
        return new StrataFlags(
            Text(f, "context") ?? "", Text(f, "parallel") ?? "", Text(f, "kv") ?? "", Text(f, "vision") ?? "",
            Text(f, "thinking") ?? "", Text(f, "kv-resident") ?? "", Text(f, "gpu") ?? "");
    }

    public static (string? Error, StrataInfo? Info) ParseStrataAnswer(string answer)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer);
            RequireObject(doc.RootElement);
            var refusal = Refusal(doc.RootElement);
            if (refusal != null) return (refusal, null);
            var flags = ReadFlags(doc.RootElement);
            if (flags == null) return ("the strata answer did not carry its flags.", null);
            return (null, new StrataInfo(Text(doc.RootElement, "service") ?? "", flags));
        }
        catch (System.Text.Json.JsonException) { return (NotJson(answer), null); }
    }

    public static (string? Error, StrataFlags? Flags, bool NeedsRestart, string? Note) ParseStrataSetAnswer(string answer)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer);
            RequireObject(doc.RootElement);
            var refusal = Refusal(doc.RootElement);
            if (refusal != null) return (refusal, null, false, null);
            return (null, ReadFlags(doc.RootElement), Flag(doc.RootElement, "needsRestart"), Text(doc.RootElement, "note"));
        }
        catch (System.Text.Json.JsonException) { return (NotJson(answer), null, false, null); }
    }

    public static (string? Error, bool Restarting, string? Note) ParseStrataRestartAnswer(string answer)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer);
            RequireObject(doc.RootElement);
            var refusal = Refusal(doc.RootElement);
            if (refusal != null) return (refusal, false, null);
            return (null, Flag(doc.RootElement, "restarting"), Text(doc.RootElement, "note"));
        }
        catch (System.Text.Json.JsonException) { return (NotJson(answer), false, null); }
    }

    public static (string? Error, StrataStatus? Status) ParseStrataStatusAnswer(string answer)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer);
            RequireObject(doc.RootElement);
            var refusal = Refusal(doc.RootElement);
            if (refusal != null) return (refusal, null);
            return (null, new StrataStatus(
                Text(doc.RootElement, "service") ?? "", Flag(doc.RootElement, "loaded"), Count(doc.RootElement, "running"),
                Text(doc.RootElement, "state") ?? "", Count(doc.RootElement, "busySlots")));
        }
        catch (System.Text.Json.JsonException) { return (NotJson(answer), null); }
    }

    public static (string? Error, ImageGenInfo? Info) ParseImageGenAnswer(string answer)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer);
            RequireObject(doc.RootElement);
            var refusal = Refusal(doc.RootElement);
            if (refusal != null) return (refusal, null);
            var root = doc.RootElement;
            var models = root.TryGetProperty("models", out var m) && m.ValueKind == System.Text.Json.JsonValueKind.Array
                ? m.EnumerateArray().Select(x => x.GetString() ?? "").Where(s => s.Length > 0).ToList()
                : new List<string>();
            var unit = Text(root, "unit");
            return (null, new ImageGenInfo(Text(root, "service") ?? "", unit == null ? null : ImageGenUnit.Parse(unit), models));
        }
        catch (System.Text.Json.JsonException) { return (NotJson(answer), null); }
    }

    public static (string? Error, ImageGenApply? Result) ParseImageGenApplyAnswer(string answer)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer);
            RequireObject(doc.RootElement);
            var refusal = Refusal(doc.RootElement);
            if (refusal != null) return (refusal, null);
            return (null, new ImageGenApply(Text(doc.RootElement, "service") ?? "", Flag(doc.RootElement, "portUp"), Text(doc.RootElement, "note")));
        }
        catch (System.Text.Json.JsonException) { return (NotJson(answer), null); }
    }

    /// <summary>Parses an ops answer, or says honestly that the server printed something else.</summary>
    public static (string? Error, List<string>? Operators, int? SharedMax) ParseOpsAnswer(string answer)
    {
        try
        {
            return ParseOperatorAnswer(answer);
        }
        catch (System.Text.Json.JsonException)
        {
            return (NotJson(answer), null, null);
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
        int? shared = root.TryGetProperty("sharedMax", out var m) && m.ValueKind == System.Text.Json.JsonValueKind.Number && m.TryGetInt32(out var mv) ? mv : null;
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
