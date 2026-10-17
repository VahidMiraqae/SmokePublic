using System;

namespace AShort.Jira.Services;

/// <summary>
/// Compact duration text: at most the two highest-order non-zero units
/// (e.g. "2d 3h", "4h 12m", "29m 42s").
/// The second unit is dropped when it is zero, and also when the leading unit
/// is large enough that the second would be noise (e.g. "342d", not "342d 11h").
/// Uses an 8-hour work day (Jira's own convention); FormatAgo uses a real 24-hour day.
/// </summary>
public static class DurationFormat
{
    private const long HoursPerWorkDay = 8;
    private const long HoursPerCalendarDay = 24;

    // Beyond these magnitudes the next-smaller unit is noise rather than information.
    private const long MaxDaysForHours = 30;
    private const long MaxHoursForMinutes = 10;

    public static string Format(TimeSpan t) => Format(t, HoursPerWorkDay);

    public static string FormatAgo(DateTime pastMoment) => Format(DateTime.Now - pastMoment, HoursPerCalendarDay) + " ago";

    private static string Format(TimeSpan t, long hoursPerDay)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;

        var totalSeconds = (long)t.TotalSeconds;
        var seconds = totalSeconds % 60;
        var totalMinutes = totalSeconds / 60;
        var minutes = totalMinutes % 60;
        var totalHours = totalMinutes / 60;
        var hours = totalHours % hoursPerDay;
        var days = totalHours / hoursPerDay;

        if (days != 0)
            return hours != 0 && days < MaxDaysForHours ? $"{days}d {hours}h" : $"{days}d";
        if (hours != 0)
            return minutes != 0 && hours < MaxHoursForMinutes ? $"{hours}h {minutes}m" : $"{hours}h";
        if (minutes != 0)
            return seconds != 0 ? $"{minutes}m {seconds}s" : $"{minutes}m";
        return $"{seconds}s";
    }
}
