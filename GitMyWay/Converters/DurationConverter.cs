using System.Globalization;
using System.Windows.Data;

namespace GitMyWay.Converters;

/// <summary>Formats a TimeSpan as at most its two highest-order non-zero units (e.g. "3h 4m",
/// "35s"), rather than the default "hh:mm:ss" clock style.</summary>
public class DurationConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not TimeSpan t) return value;
        return DurationFormat.Format(t);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public static class DurationFormat
{
    /// <summary>This app's tracked/logged time is a working duration, not a wall-clock one --
    /// matches Jira's own default "a day is 8 hours" convention.</summary>
    private const long HoursPerWorkDay = 8;

    /// <summary>A real calendar day, for wall-clock "how long ago" displays (see <see cref="FormatAgo"/>)
    /// as opposed to tracked/logged work time, which uses an 8-hour day instead.</summary>
    private const long HoursPerCalendarDay = 24;

    /// <summary>Beyond these magnitudes the next-smaller unit is noise, so it is dropped.</summary>
    private const long MaxDaysForHours = 30;
    private const long MaxHoursForMinutes = 10;

    /// <summary>
    /// Shows at most the two highest-order non-zero units (days/hours/minutes/seconds), dropping
    /// everything below them -- "1h 5m" not "1h 5m 30s", "35s" not "0m 35s". Whichever unit is
    /// picked as the top one is always paired with the next one down even if that one is itself
    /// zero when the leading unit is small (e.g. "3h 0m" stays "3h"), and is dropped outright when
    /// the leading unit is large enough that it would be noise ("342d", not "342d 11h"). Uses an
    /// 8-hour work day; see <see cref="FormatAgo"/> for the 24-hour calendar-day equivalent.
    /// </summary>
    public static string Format(TimeSpan t) => Format(t, HoursPerWorkDay);

    /// <summary>Same cascading two-unit format as <see cref="Format(TimeSpan)"/>, but as elapsed
    /// wall-clock time since <paramref name="pastMoment"/>, using a real 24-hour day -- an issue
    /// created 26 hours ago reads "1d 2h ago", not "3d 2h ago" (26 / 8-hour-workdays), since "how
    /// long ago was this created" is a calendar concept, not a tracked-work-time one.</summary>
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

        if (days != 0) return hours != 0 && days < MaxDaysForHours ? $"{days}d {hours}h" : $"{days}d";
        if (hours != 0) return minutes != 0 && hours < MaxHoursForMinutes ? $"{hours}h {minutes}m" : $"{hours}h";
        if (minutes != 0) return seconds != 0 ? $"{minutes}m {seconds}s" : $"{minutes}m";
        return $"{seconds}s";
    }
}
