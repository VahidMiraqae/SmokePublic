using System.Globalization;
using System.Text.Json;
using System.Windows.Threading;
using Smoke.Services;

namespace Smoke.Data;

/// <summary>
/// Keeps three top bar indicators for the Usage page: the share left of the 5-hour and the weekly allowance,
/// and the whole-usage gap to pace. The bar empties as the allowance is used, and the colour follows how little is left.
/// The gap is shown as a number in the colour of its state: red ahead of pace, yellow on pace, green behind.
/// Runs in the host, so it works while the Smoke page is closed. An indicator is removed when its window has no
/// reset within reach, the same as the Usage page asking for a new reset.
/// </summary>
public static class UsageIndicators
{
    private const string UsageKey = "ashort.usage";
    private const string FiveKey = "usage.five";
    private const string WeekKey = "usage.week";
    private const string WholeKey = "usage.whole";
    // Gap in points either side of pace that still counts as on pace. Same band as the Usage page.
    private const double GapBand = 5;
    // Whole percent left: under 10 is red, under 25 is yellow.
    private const int AlertAtMost = 9;
    private const int WarnAtMost = 24;
    // Line icons on a 24 x 24 grid, drawn as strokes of LineWidth with round ends: a "5" and a "W".
    private const string FiveIcon = "M19 5H7V11H14.5C17.5 11 20 12.5 20 15.5C20 18.5 17.5 20 14.5 20H7";
    private const string WeekIcon = "M3 5L7 19L12 9L17 19L21 5";
    // The Claude spark as a filled shape on a 24 x 24 grid (Simple Icons, CC0).
    private const string ClaudeIcon = "m4.7144 15.9555 4.7174-2.6471.079-.2307-.079-.1275h-.2307l-.7893-.0486-2.6956-.0729-2.3375-.0971-2.2646-.1214-.5707-.1215-.5343-.7042.0546-.3522.4797-.3218.686.0608 1.5179.1032 2.2767.1578 1.6514.0972 2.4468.255h.3886l.0546-.1579-.1336-.0971-.1032-.0972L6.973 9.8356l-2.55-1.6879-1.3356-.9714-.7225-.4918-.3643-.4614-.1578-1.0078.6557-.7225.8803.0607.2246.0607.8925.686 1.9064 1.4754 2.4893 1.8336.3643.3035.1457-.1032.0182-.0728-.164-.2733-1.3539-2.4467-1.445-2.4893-.6435-1.032-.17-.6194c-.0607-.255-.1032-.4674-.1032-.7285L6.287.1335 6.6997 0l.9957.1336.419.3642.6192 1.4147 1.0018 2.2282 1.5543 3.0296.4553.8985.2429.8318.091.255h.1579v-.1457l.1275-1.706.2368-2.0947.2307-2.6957.0789-.7589.3764-.9107.7468-.4918.5828.2793.4797.686-.0668.4433-.2853 1.8517-.5586 2.9021-.3643 1.9429h.2125l.2429-.2429.9835-1.3053 1.6514-2.0643.7286-.8196.85-.9046.5464-.4311h1.0321l.759 1.1293-.34 1.1657-1.0625 1.3478-.8804 1.1414-1.2628 1.7-.7893 1.36.0729.1093.1882-.0183 2.8535-.607 1.5421-.2794 1.8396-.3157.8318.3886.091.3946-.3278.8075-1.967.4857-2.3072.4614-3.4364.8136-.0425.0304.0486.0607 1.5482.1457.6618.0364h1.621l3.0175.2247.7892.522.4736.6376-.079.4857-1.2142.6193-1.6393-.3886-3.825-.9107-1.3113-.3279h-.1822v.1093l1.0929 1.0686 2.0035 1.8092 2.5075 2.3314.1275.5768-.3218.4554-.34-.0486-2.2039-1.6575-.85-.7468-1.9246-1.621h-.1275v.17l.4432.6496 2.3436 3.5214.1214 1.0807-.17.3521-.6071.2125-.6679-.1214-1.3721-1.9246L14.38 17.959l-1.1414-1.9428-.1397.079-.674 7.2552-.3156.3703-.7286.2793-.6071-.4614-.3218-.7468.3218-1.4753.3886-1.9246.3157-1.53.2853-1.9004.17-.6314-.0121-.0425-.1397.0182-1.4328 1.9672-2.1796 2.9446-1.7243 1.8456-.4128.164-.7164-.3704.0667-.6618.4008-.5889 2.386-3.0357 1.4389-1.882.929-1.0868-.0062-.1579h-.0546l-6.3385 4.1164-1.1293.1457-.4857-.4554.0608-.7467.2307-.2429 1.9064-1.3114Z";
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
            ShowWhole(usage, now);
        }
        catch (Exception ex)
        {
            // Try again on the next tick; the log shows why it failed.
            ErrorLog.WriteOnce("usage indicators", ex);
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

    // Whole usage: the window furthest ahead of its pace gives the gap, the same rule as the Usage page.
    private static void ShowWhole(JsonElement usage, DateTime now)
    {
        var active = ActiveSchedule(usage);
        Pace? worst = null;
        var windowLabel = string.Empty;
        var windows = new[] { (Section: "five", Label: "5-hour window", Length: FiveHours, Weekly: false), (Section: "week", Label: "Weekly window", Length: OneWeek, Weekly: true) };
        foreach (var window in windows)
        {
            if (usage.ValueKind != JsonValueKind.Object || !usage.TryGetProperty(window.Section, out var settings) || settings.ValueKind != JsonValueKind.Object) continue;
            var pace = ReadPace(settings, now, window.Length, window.Weekly, active);
            if (pace is null) continue;
            if (worst is null || pace.Gap > worst.Gap)
            {
                worst = pace;
                windowLabel = window.Label;
            }
        }

        if (worst is null)
        {
            if (Shown.Remove(WholeKey)) TopBarStore.Remove(WholeKey);
            return;
        }

        var remaining = 100 - worst.Used;
        var gap = worst.Gap;
        var (severity, state) = remaining <= 0 ? (TopBarSeverity.Alert, "allowance used up")
            : gap > GapBand ? (TopBarSeverity.Alert, "ahead of pace")
            : Math.Abs(gap) <= GapBand ? (TopBarSeverity.Warn, "on pace")
            : (TopBarSeverity.Ok, "behind pace");
        var value = Math.Round(Math.Abs(gap)).ToString(CultureInfo.InvariantCulture);
        var label = $"Whole usage · {state}";
        var detail = $"Real {Math.Round(worst.Used).ToString(CultureInfo.InvariantCulture)}% · on pace {Math.Round(worst.ElapsedPct).ToString(CultureInfo.InvariantCulture)}% · {windowLabel}";
        var signature = $"{label}|{detail}|{severity}|{value}";
        if (Shown.TryGetValue(WholeKey, out var last) && last == signature) return;

        TopBarStore.Set(new TopBarIndicator(
            Key: WholeKey,
            Owner: "usage",
            Shape: TopBarShape.Hexagon,
            Severity: severity,
            Motion: TopBarMotion.Steady,
            Label: label,
            Detail: detail,
            Route: "/usage",
            ExpiresAt: null,
            UpdatedAt: now,
            Icon: ClaudeIcon,
            Badge: value));
        Shown[WholeKey] = signature;
    }

    // Used percent and the share of the window's active time that has passed, for one section.
    private static Pace? ReadPace(JsonElement settings, DateTime now, TimeSpan length, bool weekly, Active active)
    {
        var used = Number(Scalar(settings, "used"));
        if (used is null || !Clock(Scalar(settings, "time"), out var hour, out var minute)) return null;

        int? day = null;
        if (weekly)
        {
            if (!int.TryParse(Scalar(settings, "day"), NumberStyles.None, CultureInfo.InvariantCulture, out var d) || d is < 0 or > 6) return null;
            day = d;
        }

        var resetAt = NextAt(now, hour, minute, day);
        if (resetAt - now > length) return null;
        var start = resetAt - length;
        var total = ActiveBetween(start, resetAt, active);
        if (total <= TimeSpan.Zero) return null;
        var elapsedPct = (double)ActiveBetween(start, now, active).Ticks / total.Ticks * 100;
        return new Pace(Math.Clamp(used.Value, 0, 100), elapsedPct);
    }

    // The window's active time between from and to: active days inside the active hours.
    private static TimeSpan ActiveBetween(DateTime from, DateTime to, Active active)
    {
        var total = TimeSpan.Zero;
        for (var day = from.Date; day < to; day = day.AddDays(1))
        {
            if (!active.Days[(int)day.DayOfWeek]) continue;
            var open = day.AddHours(active.OpenHour).AddMinutes(active.OpenMinute);
            var close = day.AddHours(active.CloseHour).AddMinutes(active.CloseMinute);
            var start = open > from ? open : from;
            var end = close < to ? close : to;
            if (end > start) total += end - start;
        }
        return total;
    }

    // The Usage page's active schedule, or its default when the saved one is missing or unreadable.
    private static Active ActiveSchedule(JsonElement usage)
    {
        var fallback = new Active(8, 0, 18, 0, new[] { true, true, true, true, false, false, true });
        if (usage.ValueKind != JsonValueKind.Object || !usage.TryGetProperty("active", out var sched) || sched.ValueKind != JsonValueKind.Object) return fallback;
        if (!Clock(Scalar(sched, "start"), out var openHour, out var openMinute) || !Clock(Scalar(sched, "end"), out var closeHour, out var closeMinute)) return fallback;
        var days = new bool[7];
        if (sched.TryGetProperty("days", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var n) && n is >= 0 and <= 6) days[n] = true;
            }
        }
        return new Active(openHour, openMinute, closeHour, closeMinute, days);
    }

    private sealed record Pace(double Used, double ElapsedPct)
    {
        public double Gap => Used - ElapsedPct;
    }

    // Days are indexed 0 = Sunday to 6 = Saturday.
    private sealed record Active(int OpenHour, int OpenMinute, int CloseHour, int CloseMinute, bool[] Days);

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
