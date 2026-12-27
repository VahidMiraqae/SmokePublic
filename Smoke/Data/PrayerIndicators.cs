using System.Text.Json;
using System.Windows.Threading;
using Smoke.Services;

namespace Smoke.Data;

/// <summary>
/// Keeps one top bar indicator per saved prayer location, showing the next prayer or sun time.
/// Runs in the host, so it works while the Smoke page is closed. Each event pulses once, from its
/// alert time until a minute after it. The bar shows the share of time left before the next event: red under
/// 15 minutes left, green otherwise. Each icon takes its colour from the time of day.
/// </summary>
public static class PrayerIndicators
{
    private const string CardsKey = "smoke.prayer.cards";
    private const string LegacyKey = "smoke.prayer"; // single location, before multiple locations were added
    private const string KeyPrefix = "prayer.";
    private const long OneMinute = 60000;
    private const long OneDay = 86400000;
    private const int AlertMinutes = 15;
    private static DispatcherTimer? _timer;

    // Indicator key -> last label and whether that label was set with a pulse. Only changes are sent to the top bar.
    private static readonly Dictionary<string, (string Label, bool Pulsed)> Shown = new();

    // Events already pulsed: "{location}|{event}|{instant}" -> the event's instant, so old entries can be dropped.
    private static readonly Dictionary<string, long> Announced = new();

    private sealed record Location(string Id, string Name, double Lat, double Lon, TimeZoneInfo Zone, Dictionary<string, int?> Alerts);

    private sealed record Event(string Key, string Name, long At, int? Lead);

    /// <summary>Call on the UI thread.</summary>
    public static void Start()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Tick();
    }

    private static void Tick()
    {
        try
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var active = new HashSet<string>();
            foreach (var location in LoadLocations())
            {
                var key = KeyPrefix + location.Id;
                active.Add(key);
                Update(key, location, now);
            }

            foreach (var key in Shown.Keys.Where(k => !active.Contains(k)).ToList())
            {
                Shown.Remove(key);
                TopBarStore.Remove(key);
            }

            // An event can only pulse while it is current, so entries a day old are no longer needed.
            foreach (var (id, at) in Announced.Where(a => a.Value + OneDay < now).ToList())
            {
                Announced.Remove(id);
            }
        }
        catch (Exception ex)
        {
            // Try again on the next tick; the log shows why it failed.
            ErrorLog.WriteOnce("prayer indicators", ex);
        }
    }

    private static void Update(string key, Location location, long now)
    {
        // The event being shown: the first one not yet a minute past.
        var events = Upcoming(location, now);
        var current = events.FirstOrDefault(e => e.At + OneMinute > now);
        if (current is null) return;

        var progress = TimeLeftPercent(events, current, now);
        var time = PrayerTimes.FormatTime(current.At, location.Zone);
        var label = $"{location.Name} · {current.Name} · {time}";
        var triggerOpen = current.Lead is int lead && current.At - lead * OneMinute <= now;
        var announceId = $"{location.Id}|{current.Key}|{current.At}";
        var pulse = triggerOpen && !Announced.ContainsKey(announceId);

        var needsSend = !Shown.TryGetValue(key, out var last) || last.Label != label || (pulse && !last.Pulsed);
        if (!needsSend)
        {
            TopBarStore.SetProgress(key, progress);
            return;
        }

        if (pulse) Announced[announceId] = current.At;
        var minutesLeft = current.At > now ? (long)Math.Ceiling((current.At - now) / (double)OneMinute) : 0;
        var detail = pulse && minutesLeft > 0 ? $"{minutesLeft} minutes until {current.Name}" : null;

        TopBarStore.Set(new TopBarIndicator(
            Key: key,
            Owner: "prayer",
            Shape: TopBarShape.Circle,
            Severity: TopBarSeverity.Info,
            Motion: pulse ? TopBarMotion.Pulse : TopBarMotion.Steady,
            Label: label,
            Detail: detail,
            Route: "/prayer",
            ExpiresAt: null,
            UpdatedAt: DateTime.Now,
            Icon: PrayerIcons.For(current.Key),
            Progress: progress,
            ProgressBands: BandsFor(events, current),
            Tint: PrayerIcons.ColorFor(current.Key)));
        Shown[key] = (label, pulse);
    }

    // Milliseconds from the previous event to this one, or null when there is no previous event.
    private static long? SpanOf(List<Event> events, Event current)
    {
        var index = events.IndexOf(current);
        if (index <= 0) return null;
        var span = current.At - events[index - 1].At;
        return span > 0 ? span : null;
    }

    // Share of the time from the previous event to this one that is still left, 0-100. The bar empties as the event nears.
    private static int? TimeLeftPercent(List<Event> events, Event current, long now)
    {
        if (SpanOf(events, current) is not { } span) return null;
        var left = Math.Clamp((current.At - now) / (double)span, 0, 1);
        return (int)Math.Round(left * 100);
    }

    // Bar colours: red while less than AlertMinutes are left (progress at or below the threshold), green otherwise.
    private static List<TopBarProgressBand>? BandsFor(List<Event> events, Event current)
    {
        if (SpanOf(events, current) is not { } span) return null;
        var alertUpTo = (int)Math.Min(100, Math.Floor(AlertMinutes * OneMinute * 100.0 / span));
        return new List<TopBarProgressBand>
        {
            new(alertUpTo, TopBarSeverity.Alert),
            new(100, TopBarSeverity.Ok),
        };
    }

    // Prayers and sun times for yesterday, today and tomorrow, in time order, with their alert lead (null = no alert).
    // Yesterday is included so the first event of today has a start for its ring.
    private static List<Event> Upcoming(Location location, long now)
    {
        var events = new List<Event>();
        foreach (var offset in new long[] { -OneDay, 0, OneDay })
        {
            var (y, m, d) = PrayerTimes.LocalDate(now + offset, location.Zone);
            var instants = PrayerTimes.InstantsFor(location.Lat, location.Lon, y, m, d);
            foreach (var (key, name) in PrayerTimes.Day)
            {
                if (instants[key] is not { } at) continue;
                var lead = location.Alerts.TryGetValue(key, out var value) ? value : null;
                events.Add(new Event(key, name, at, lead));
            }
        }
        return events.OrderBy(e => e.At).ToList();
    }

    // Same rules as loadCards() in prayerWatcher.js: the saved list, or the old single location.
    private static List<Location> LoadLocations()
    {
        var (cards, _) = KvStore.Get(CardsKey);
        if (cards.ValueKind == JsonValueKind.Array)
        {
            return cards.EnumerateArray().Select(c => Parse(c, null)).OfType<Location>().ToList();
        }

        var (old, _) = KvStore.Get(LegacyKey);
        var single = Parse(old, "main");
        return single is null ? new List<Location>() : new List<Location> { single };
    }

    private static Location? Parse(JsonElement card, string? fallbackId)
    {
        if (card.ValueKind != JsonValueKind.Object) return null;
        if (!card.TryGetProperty("city", out var city) || city.ValueKind != JsonValueKind.Object) return null;

        var id = fallbackId ?? (card.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : null);
        if (string.IsNullOrEmpty(id)) return null;
        if (!Number(city, "lat", out var lat) || !Number(city, "lon", out var lon)) return null;
        if (!city.TryGetProperty("tz", out var tz) || tz.ValueKind != JsonValueKind.String) return null;
        var zone = FindZone(tz.GetString()!);
        if (zone is null) return null;

        var name = city.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
        return new Location(id, name, lat, lon, zone, AlertsOf(card));
    }

    // Per-prayer alerts: { fajr: 10, dhuhr: null, ... }. Older settings had one `notify` flag meaning "alert at the time".
    private static Dictionary<string, int?> AlertsOf(JsonElement settings)
    {
        var result = new Dictionary<string, int?>();
        if (settings.TryGetProperty("alerts", out var alerts) && alerts.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in alerts.EnumerateObject())
            {
                result[p.Name] = p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var lead) ? lead : null;
            }
            return result;
        }

        if (settings.TryGetProperty("notify", out var notify) && notify.ValueKind == JsonValueKind.True)
        {
            foreach (var (key, _) in PrayerTimes.Day) result[key] = 0;
        }
        return result;
    }

    private static bool Number(JsonElement obj, string name, out double value)
    {
        value = 0;
        return obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out value);
    }

    private static TimeZoneInfo? FindZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return null; }
    }
}
