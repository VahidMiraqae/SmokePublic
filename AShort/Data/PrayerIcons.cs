namespace AShort.Data;

/// <summary>
/// One filled icon per prayer time, drawn on a 24 x 24 grid with even-odd fill. The prayer section and the
/// top bar both draw these paths, so the web copy in ashort-ui/src/lib/prayerIcons.js must match.
/// Sent with each top bar indicator, so the top bar does not need to know what the icons mean.
/// </summary>
public static class PrayerIcons
{
    private const string Sun = "M12 7A5 5 0 1 0 12 17A5 5 0 1 0 12 7Z M19.5 11H22V13H19.5Z M11 19.5V22H13V19.5Z M2 11H4.5V13H2Z M13 4.5V2H11V4.5Z M16.6 18L18.36 19.78L19.78 18.36L18.01 16.6Z M18.01 7.4L19.78 5.64L18.36 4.22L16.6 5.99Z M5.99 16.6L4.22 18.36L5.64 19.78L7.4 18.01Z M7.4 5.99L5.64 4.22L4.22 5.64L5.99 7.4Z";
    private const string HalfSun = "M7 16A5 5 0 0 1 17 16Z";
    private const string Horizon = "M3 18H21V19.6H3Z";

    private static readonly Dictionary<string, string> ByKey = new()
    {
        ["imsak"] = "M11 3.5A7.5 7.5 0 1 0 19.5 14A6 6 0 0 1 11 3.5Z " + Horizon,
        ["fajr"] = HalfSun + " " + Horizon + " M5 21H19V22.5H5Z",
        ["sunrise"] = HalfSun + " " + Horizon + " M12 1L16 5.5H13V9H11V5.5H8Z",
        ["dhuhr"] = Sun,
        ["asr"] = "M6 16A4 4 0 0 1 14 16Z " + Horizon + " M17 14H21V15.5H17Z M16 9.5L17.5 8L19 9.5L17.5 11Z",
        ["sunset"] = HalfSun + " " + Horizon + " M11 1H13V4.5H16L12 9L8 4.5H11Z",
        ["maghrib"] = HalfSun + " " + Horizon + " M17 2.5A5 5 0 1 0 21.5 9.5A4 4 0 0 1 17 2.5Z",
        ["isha"] = "M14 3A8 8 0 1 0 21 14A6.5 6.5 0 0 1 14 3Z M6 15L6.9 17.1L9 18L6.9 18.9L6 21L5.1 18.9L3 18L5.1 17.1Z",
        ["midnight"] = "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2Z M12 4.5A7.5 7.5 0 1 1 12 19.5A7.5 7.5 0 1 1 12 4.5Z M11 6.5H13V12.5H11Z",
    };

    // Icon colour by time of day, so the prayers are easy to tell apart on the top bar. Readable on the dark bar.
    private static readonly Dictionary<string, string> ColorByKey = new()
    {
        ["imsak"] = "#6366F1",
        ["fajr"] = "#A78BFA",
        ["sunrise"] = "#FB923C",
        ["dhuhr"] = "#FACC15",
        ["asr"] = "#2DD4BF",
        ["sunset"] = "#F472B6",
        ["maghrib"] = "#E879F9",
        ["isha"] = "#60A5FA",
        ["midnight"] = "#94A3B8",
    };

    /// <summary>Icon path for a prayer or sun-time key (imsak, fajr, sunrise, ...), or null if unknown.</summary>
    public static string? For(string key) => ByKey.TryGetValue(key, out var path) ? path : null;

    /// <summary>Icon colour (#RRGGBB) for a prayer or sun-time key, or null if unknown.</summary>
    public static string? ColorFor(string key) => ColorByKey.TryGetValue(key, out var color) ? color : null;
}
