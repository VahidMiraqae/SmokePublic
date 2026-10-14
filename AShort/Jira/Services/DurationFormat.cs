using System;

namespace AShort.Jira.Services;

/// <summary>
/// Port of GitMyWay's DurationFormat: at most the two highest-order non-zero units.
/// Uses an 8-hour work day (Jira's own convention); FormatAgo uses a real 24-hour day.
/// </summary>
public static class DurationFormat
{
    private const long HoursPerWorkDay = 8;
    private const long HoursPerCalendarDay = 24;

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

        if (days != 0) return $"{days}d {hours}h";
        if (hours != 0) return $"{hours}h {minutes}m";
        if (minutes != 0) return $"{minutes}m {seconds}s";
        return $"{seconds}s";
    }
}
