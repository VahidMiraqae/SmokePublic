using System.Text.Json;
using Smoke.Data;

namespace Smoke.Services;

/// <summary>Icon shape: says which kind of thing the indicator is. Chosen by the sending app.</summary>
public enum TopBarShape { Circle, Triangle, Square, Diamond, Hexagon, Arrow }

/// <summary>Colour: how bad or urgent the state is.</summary>
public enum TopBarSeverity { Neutral, Info, Ok, Warn, Alert }

/// <summary>Motion: Steady = status, Pulse = attention for a while, Blink = keeps asking until acknowledged.</summary>
public enum TopBarMotion { Steady, Pulse, Blink }

/// <summary>Progress colour band: the bar takes this colour while its progress is at or below UpTo (0-100).</summary>
public sealed record TopBarProgressBand(int UpTo, TopBarSeverity Severity);

/// <summary>
/// One icon on the top bar. Owner apps set it with a stable Key and update or remove it later.
/// Route, when set, is the web page opened when the user clicks the icon.
/// Progress, when set (0-100), is drawn as a vertical bar beside the icon. ProgressBands colour that bar.
/// Tint, when set (#RRGGBB), overrides the severity colour of the icon.
/// IconStroke, when set, draws the icon path as a line of this width instead of a filled shape.
/// Value, when set, is a short text (for example "12") drawn in the colour of the indicator instead of the icon.
/// Badge, when set, is a short text (for example "3") in a small circle at the top right of the icon.
/// </summary>
public sealed record TopBarIndicator(
    string Key,
    string Owner,
    TopBarShape Shape,
    TopBarSeverity Severity,
    TopBarMotion Motion,
    string Label,
    string? Detail,
    string? Route,
    DateTime? ExpiresAt,
    DateTime UpdatedAt,
    DateTime? AckedAt = null,
    string? Icon = null,
    int? Progress = null,
    IReadOnlyList<TopBarProgressBand>? ProgressBands = null,
    string? Tint = null,
    double? IconStroke = null,
    string? Value = null,
    string? Badge = null,
    string? Initials = null);

/// <summary>
/// Indicators shown on the always-on-top top bar. Apps are independent of the top bar: they only
/// set, update, acknowledge or remove indicators here.
/// Changed is raised on the calling thread; subscribers marshal to the UI thread.
/// </summary>
public static class TopBarStore
{
    private const int MaxMessages = 20;
    private const int MaxTextLength = 200;
    private const string MessageOwner = "message";
    private const string MutedKey = "smoke.topbar.muted";
    private const string HiddenKey = "smoke.topbar.hidden";
    private const string StripKey = "smoke.topbar.strip";
    private const string MessagePrefix = "msg:";

    private static readonly object Gate = new();
    private static readonly List<TopBarIndicator> Items = new();
    private static HashSet<string>? _muted;
    private static HashSet<string>? _strip;
    private static Dictionary<string, HiddenIcon>? _hidden;
    private static readonly JsonSerializerOptions HiddenJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>An icon the user hid from the dock on its own, kept with the label and owner it had at the time.</summary>
    public sealed record HiddenIcon(string Key, string Label, string Owner);

    public static event Action? Changed;

    /// <summary>Live indicators (expired ones, those of muted owners and those the user hid are left out), in the order they were first set.</summary>
    public static IReadOnlyList<TopBarIndicator> Snapshot()
    {
        var now = DateTime.Now;
        lock (Gate)
        {
            var muted = Muted();
            var hidden = Hidden();
            return Items.Where(i => Live(i, now) && !muted.Contains(i.Owner) && !hidden.ContainsKey(i.Key)).ToList();
        }
    }

    /// <summary>The icons the user hid one by one, with the label they had, so Settings can offer to show them again.</summary>
    public static IReadOnlyList<HiddenIcon> HiddenIcons()
    {
        lock (Gate) return Hidden().Values.OrderBy(h => h.Key, StringComparer.Ordinal).ToList();
    }

    /// <summary>A one-off message icon: its key is new every time, so hiding it would remember something that can never come back.</summary>
    public static bool IsMessageKey(string key) => key.StartsWith(MessagePrefix, StringComparison.Ordinal);

    /// <summary>
    /// Hides one icon from the dock, whatever its owner sends. The indicator itself is kept, so showing it
    /// again needs no help from the owner. One-off message icons are not hidden: they are dismissed.
    /// </summary>
    public static void HideIcon(string key)
    {
        if (IsMessageKey(key)) return;
        lock (Gate)
        {
            var live = Items.FirstOrDefault(i => i.Key == key);
            var map = Hidden();
            if (live is null && !map.ContainsKey(key)) return;
            map[key] = new HiddenIcon(key, live?.Label ?? map[key].Label, live?.Owner ?? map[key].Owner);
            SaveHidden(map);
        }
        Changed?.Invoke();
    }

    /// <summary>Shows a hidden icon again. Returns false when it was not hidden. An expired indicator returns when its owner sends it next.</summary>
    public static bool ShowIcon(string key)
    {
        lock (Gate)
        {
            var map = Hidden();
            if (!map.Remove(key)) return false;
            SaveHidden(map);
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>Owners whose indicators the user has hidden from the top bar (for example "prayer").</summary>
    public static IReadOnlyList<string> MutedOwners()
    {
        lock (Gate) return Muted().OrderBy(o => o, StringComparer.Ordinal).ToList();
    }

    /// <summary>Shows or hides one owner's indicators on the top bar. The indicators themselves are kept.</summary>
    public static void SetMuted(string owner, bool muted)
    {
        lock (Gate)
        {
            var set = Muted();
            if (muted ? !set.Add(owner) : !set.Remove(owner)) return;
            KvStore.Put(MutedKey, JsonSerializer.SerializeToElement(set.OrderBy(o => o, StringComparer.Ordinal).ToList()));
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Owners the user also shows in the top bar, the strip inside the Smoke window. Off until turned on, and apart from
    /// the dock: muting an owner or hiding an icon there changes nothing here.
    /// </summary>
    public static IReadOnlyList<string> StripOwners()
    {
        lock (Gate) return Strip().OrderBy(o => o, StringComparer.Ordinal).ToList();
    }

    /// <summary>Live indicators of the owners shown in the strip.</summary>
    public static IReadOnlyList<TopBarIndicator> StripSnapshot()
    {
        var now = DateTime.Now;
        lock (Gate) return Items.Where(i => Live(i, now) && Strip().Contains(i.Owner)).ToList();
    }

    public static void SetStrip(string owner, bool shown)
    {
        lock (Gate)
        {
            var set = Strip();
            if (shown ? !set.Add(owner) : !set.Remove(owner)) return;
            KvStore.Put(StripKey, JsonSerializer.SerializeToElement(set.OrderBy(o => o, StringComparer.Ordinal).ToList()));
        }
    }

    // Called under Gate. Loads the saved list once.
    private static Dictionary<string, HiddenIcon> Hidden()
    {
        if (_hidden is not null) return _hidden;
        var map = new Dictionary<string, HiddenIcon>(StringComparer.OrdinalIgnoreCase);
        var (value, _) = KvStore.Get(HiddenKey);
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in value.EnumerateArray())
            {
                var key = e.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
                if (string.IsNullOrEmpty(key)) continue;
                map[key] = new HiddenIcon(
                    key,
                    e.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString()! : key,
                    e.TryGetProperty("owner", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString()! : "");
            }
        }
        _hidden = map;
        return map;
    }

    // Called under Gate.
    private static void SaveHidden(Dictionary<string, HiddenIcon> map) =>
        KvStore.Put(HiddenKey, JsonSerializer.SerializeToElement(
            map.Values.OrderBy(h => h.Key, StringComparer.Ordinal).ToList(), HiddenJson));

    // Called under Gate. Each loads its saved list once.
    private static HashSet<string> Muted() => _muted ??= LoadOwners(MutedKey);

    private static HashSet<string> Strip() => _strip ??= LoadOwners(StripKey);

    private static HashSet<string> LoadOwners(string key)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var (value, _) = KvStore.Get(key);
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in value.EnumerateArray())
            {
                if (e.ValueKind == JsonValueKind.String) set.Add(e.GetString()!);
            }
        }
        return set;
    }

    public static TopBarIndicator? Find(string key)
    {
        lock (Gate) return Items.FirstOrDefault(i => i.Key == key);
    }

    /// <summary>Adds the indicator, or replaces the one with the same key. An update clears any acknowledgement.</summary>
    public static TopBarIndicator Set(TopBarIndicator indicator)
    {
        lock (Gate)
        {
            var index = Items.FindIndex(i => i.Key == indicator.Key);
            if (index >= 0) Items[index] = indicator;
            else Items.Add(indicator);
            TrimMessages();
        }
        Changed?.Invoke();
        return indicator;
    }

    /// <summary>
    /// The user clicked the indicator (or its owner acknowledged it). Stops its motion and records AckedAt,
    /// which owners read back as the click result. Colour and shape stay. Returns false if the key is unknown.
    /// </summary>
    public static bool Acknowledge(string key)
    {
        bool found;
        lock (Gate)
        {
            var index = Items.FindIndex(i => i.Key == key);
            found = index >= 0;
            if (found) Items[index] = Items[index] with { Motion = TopBarMotion.Steady, AckedAt = DateTime.Now };
        }
        if (found) Changed?.Invoke();
        return found;
    }

    /// <summary>
    /// Changes only the progress ring. Motion, UpdatedAt and the acknowledgement stay as they are, so a ring
    /// that moves every minute does not restart a pulse. Returns false if the key is unknown.
    /// </summary>
    public static bool SetProgress(string key, int? progress)
    {
        bool found;
        bool changed = false;
        lock (Gate)
        {
            var index = Items.FindIndex(i => i.Key == key);
            found = index >= 0;
            if (found && Items[index].Progress != progress)
            {
                Items[index] = Items[index] with { Progress = progress };
                changed = true;
            }
        }
        if (changed) Changed?.Invoke();
        return found;
    }

    public static bool Remove(string key)
    {
        bool removed;
        lock (Gate) removed = Items.RemoveAll(i => i.Key == key) > 0;
        if (removed) Changed?.Invoke();
        return removed;
    }

    /// <summary>Drops indicators whose time to live has passed. Returns true when something was removed.</summary>
    public static bool Sweep()
    {
        var now = DateTime.Now;
        bool removed;
        lock (Gate) removed = Items.RemoveAll(i => !Live(i, now)) > 0;
        if (removed) Changed?.Invoke();
        return removed;
    }

    /// <summary>One-off message from the legacy POST /api/topbar: a pulsing diamond that stays until cleared.</summary>
    public static TopBarIndicator AddMessage(string text, TopBarSeverity severity)
    {
        var clean = text.Trim();
        if (clean.Length > MaxTextLength) clean = clean[..MaxTextLength];
        var indicator = new TopBarIndicator(
            Key: MessagePrefix + Guid.NewGuid().ToString("N"),
            Owner: MessageOwner,
            Shape: TopBarShape.Diamond,
            Severity: severity,
            Motion: TopBarMotion.Pulse,
            Label: clean,
            Detail: null,
            Route: null,
            ExpiresAt: null,
            UpdatedAt: DateTime.Now);
        return Set(indicator);
    }

    public static void Clear()
    {
        lock (Gate) Items.Clear();
        Changed?.Invoke();
    }

    /// <summary>Removes only the legacy one-off messages (what DELETE /api/topbar clears).</summary>
    public static void ClearMessages()
    {
        lock (Gate) Items.RemoveAll(i => i.Owner == MessageOwner);
        Changed?.Invoke();
    }

    private static bool Live(TopBarIndicator i, DateTime now) => i.ExpiresAt is not { } expires || expires > now;

    // Keeps only the newest legacy messages; owner indicators are never trimmed here.
    private static void TrimMessages()
    {
        var messages = Items.Where(i => i.Owner == MessageOwner).ToList();
        if (messages.Count <= MaxMessages) return;
        var drop = new HashSet<string>(messages.Take(messages.Count - MaxMessages).Select(i => i.Key));
        Items.RemoveAll(i => drop.Contains(i.Key));
    }
}
