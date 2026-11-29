using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using AShort.Services;

namespace AShort.Data;

/// <summary>
/// Keeps two top bar indicators for the Usage page: the share left of the 5-hour and the weekly allowance.
/// The bar empties as the allowance is used, and the colour follows how little is left.
/// Runs in the host, so it works while the AShort page is closed. An indicator is removed when its window has no
/// reset within reach, the same as the Usage page asking for a new reset.
/// </summary>
public static class UsageIndicators
{
    private const string UsageKey = "ashort.usage";
    private const string FiveKey = "usage.five";
    private const string WeekKey = "usage.week";
    // Whole percent left: under 10 is red, under 25 is yellow.
    private const int AlertAtMost = 9;
    private const int WarnAtMost = 24;
    // Line icons on a 24 x 24 grid, drawn as strokes of LineWidth with round ends: a "5" and a "W".
    private const string FiveIcon = "M19 5H7V11H14.5C17.5 11 20 12.5 20 15.5C20 18.5 17.5 20 14.5 20H7";
    private const string WeekIcon = "M3 5L7 19L12 9L17 19L21 5";
    private const double LineWidth = 2.4;
    private static readonly TimeSpan FiveHours = TimeSpan.FromHours(5);
    private static readonly TimeSpan OneWeek = TimeSpan.FromDays(7);
    private static DispatcherTimer? _timer;

    // Indicator key -> what it last showed. Only changes are sent to the top bar.
    private static readonly Dictionary<string, string> Shown = new();

    /// <summary>The share left of one window and the time it resets.</summary>
    public sealed record Reading(int LeftPercent, DateTime ResetAt);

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
            var (usage, _) = KvStore.Get(UsageKey);
            var now = DateTime.Now;
            Show(FiveKey, usage, "five", now, FiveHours, weekly: false);
            Show(WeekKey, usage, "week", now, OneWeek, weekly: true);
        }
        catch (Exception ex)
        {
            // Try again on the next tick; the log shows why it failed.
            ErrorLog.Write("usage indicators", ex);
        }
    }

    private static void Show(string key, JsonElement usage, string section, DateTime now, TimeSpan length, bool weekly)
    {
        var reading = usage.ValueKind == JsonValueKind.Object &&
                      usage.TryGetProperty(section, out var settings) && settings.ValueKind == JsonValueKind.Object
            ? Read(settings, now, length, weekly)
            : null;
        if (reading is null)
        {
            if (Shown.Remove(key)) TopBarStore.Remove(key);
            return;
        }

        var left = reading.LeftPercent;
        var severity = left <= AlertAtMost ? TopBarSeverity.Alert
            : left <= WarnAtMost ? TopBarSeverity.Warn
            : TopBarSeverity.Ok;
        var label = $"{(weekly ? "Weekly" : "5-hour")} usage · {left}% left";
        var detail = $"Resets {FormatReset(reading.ResetAt, now)}";
        var signature = $"{label}|{detail}|{severity}";
        if (Shown.TryGetValue(key, out var last) && last == signature) return;

        TopBarStore.Set(new TopBarIndicator(
            Key: key,
            Owner: "usage",
            Shape: weekly ? TopBarShape.Square : TopBarShape.Circle,
            Severity: severity,
            Motion: TopBarMotion.Steady,
            Label: label,
            Detail: detail,
            Route: "/usage",
            ExpiresAt: null,
            UpdatedAt: now,
            Icon: weekly ? WeekIcon : FiveIcon,
            IconStroke: LineWidth,
            Progress: left,
            ProgressBands: new List<TopBarProgressBand>
            {
                new(AlertAtMost, TopBarSeverity.Alert),
                new(WarnAtMost, TopBarSeverity.Warn),
                new(100, TopBarSeverity.Ok),
            }));
        Shown[key] = signature;
    }

    /// <summary>
    /// Reads one section of the Usage page settings ({ used, time, day }). Null when the used percent or the reset
    /// is not set, or when the next reset is further away than the window, as the Usage page reports it.
    /// </summary>
    public static Reading? Read(JsonElement settings, DateTime now, TimeSpan length, bool weekly)
    {
        var used = Number(Scalar(settings, "used"));
        if (used is null || !Clock(Scalar(settings, "time"), out var hour, out var minute)) return null;

        int? day = null;
        if (weekly)
        {
            if (!int.TryParse(Scalar(settings, "day"), NumberStyles.None, CultureInfo.InvariantCulture, out var d) || d is < 0 or > 6)
            {
                return null;
            }
            day = d;
        }

        var resetAt = NextAt(now, hour, minute, day);
        if (resetAt - now > length) return null;
        var left = (int)Math.Round(100 - Math.Clamp(used.Value, 0, 100));
        return new Reading(left, resetAt);
    }

    // Next moment after now at the clock time, on the weekday (0 = Sunday) or on any day when day is null.
    private static DateTime NextAt(DateTime now, int hour, int minute, int? day)
    {
        var at = now.Date.AddHours(hour).AddMinutes(minute);
        if (day is int weekday) at = at.AddDays((weekday - (int)at.DayOfWeek + 7) % 7);
        if (at <= now) at = at.AddDays(day is null ? 1 : 7);
        return at;
    }

    // "HH:mm" today, or "Ddd HH:mm" on another day.
    private static string FormatReset(DateTime resetAt, DateTime now) =>
        resetAt.Date == now.Date
            ? resetAt.ToString("HH:mm", CultureInfo.InvariantCulture)
            : resetAt.ToString("ddd HH:mm", CultureInfo.InvariantCulture);

    // The page stores numbers as text, and older saves may hold JSON numbers, so both are read.
    private static string? Scalar(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var el)) return null;
        return el.ValueKind switch
        {
            JsonValueKind.String => el.GetString(),
            JsonValueKind.Number => el.GetRawText(),
            _ => null,
        };
    }

    private static double? Number(string? text) =>
        text is not null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static bool Clock(string? text, out int hour, out int minute)
    {
        hour = 0;
        minute = 0;
        if (text is null || text.Length != 5 || text[2] != ':') return false;
        return int.TryParse(text[..2], NumberStyles.None, CultureInfo.InvariantCulture, out hour) && hour is >= 0 and <= 23 &&
               int.TryParse(text[3..], NumberStyles.None, CultureInfo.InvariantCulture, out minute) && minute is >= 0 and <= 59;
    }
}
