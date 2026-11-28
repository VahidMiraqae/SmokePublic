namespace AShort.Data;

/// <summary>
/// Shia prayer and sun times, as published by the Tehran University Geophysics Institute.
/// Port of ashort-ui/src/lib/prayerTimes.js; the two must give the same times.
/// </summary>
public static class PrayerTimes
{
    /// <summary>Day order with the display names. Keys match the web app's DAY list.</summary>
    public static readonly (string Key, string Name)[] Day =
    {
        ("imsak", "امساک"),
        ("fajr", "اذان صبح"),
        ("sunrise", "طلوع"),
        ("dhuhr", "اذان ظهر"),
        ("asr", "اذان عصر"),
        ("sunset", "غروب"),
        ("maghrib", "اذان مغرب"),
        ("isha", "اذان عشا"),
        ("midnight", "نیمه شب"),
    };

    private const double Rad = Math.PI / 180;

    private readonly record struct Sun(double Decl, double Eqt);

    private readonly record struct Events(
        double? Fajr, double? Sunrise, double Dhuhr, double? Asr, double? Sunset, double? Maghrib, double? Isha);

    // Low-precision solar declination and equation of time for a Julian day.
    private static Sun SunAt(double jd)
    {
        var T = (jd - 2451545) / 36525;
        var L0 = (280.46646 + T * (36000.76983 + T * 0.0003032)) % 360;
        var M = (357.52911 + T * (35999.05029 - 0.0001537 * T)) * Rad;
        var e = 0.016708634 - T * (0.000042037 + 0.0000001267 * T);
        var C = Math.Sin(M) * (1.914602 - T * (0.004817 + 0.000014 * T))
              + Math.Sin(2 * M) * (0.019993 - 0.000101 * T)
              + Math.Sin(3 * M) * 0.000289;
        var omega = 125.04 - 1934.136 * T;
        var lambda = (L0 + C - 0.00569 - 0.00478 * Math.Sin(omega * Rad)) * Rad;
        var eps0 = 23 + (26 + (21.448 - T * (46.815 + T * (0.00059 - T * 0.001813))) / 60) / 60;
        var eps = (eps0 + 0.00256 * Math.Cos(omega * Rad)) * Rad;
        var decl = Math.Asin(Math.Sin(eps) * Math.Sin(lambda));
        var y = Math.Pow(Math.Tan(eps / 2), 2);
        var L0r = L0 * Rad;
        var eqt = 4 * (y * Math.Sin(2 * L0r)
                       - 2 * e * Math.Sin(M)
                       + 4 * e * y * Math.Sin(M) * Math.Cos(2 * L0r)
                       - 0.5 * y * y * Math.Sin(4 * L0r)
                       - 1.25 * e * e * Math.Sin(2 * M)) / Rad; // minutes
        return new Sun(decl, eqt);
    }

    // Minutes from solar noon at which the sun reaches altitude alt (degrees), or null if it never does.
    private static double? HalfArc(double alt, double lat, double decl)
    {
        var v = (Math.Sin(alt * Rad) - Math.Sin(lat * Rad) * Math.Sin(decl)) / (Math.Cos(lat * Rad) * Math.Cos(decl));
        return v < -1 || v > 1 ? null : Math.Acos(v) / Rad * 4;
    }

    // Event times in minutes after UTC midnight of the calendar date y-m-d.
    private static Events DayMinutes(double lat, double lon, int y, int m, int d)
    {
        var jd = new DateTimeOffset(y, m, d, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() / 86400000.0 + 2440587.5;
        var (decl, eqt) = SunAt(jd);
        var noon = 720 - 4 * lon - eqt;
        var asrAlt = Math.Atan(1 / (1 + Math.Abs(Math.Tan(lat * Rad - decl)))) / Rad;
        double? Before(double alt) { var h = HalfArc(alt, lat, decl); return h is null ? null : noon - h; }
        double? After(double alt) { var h = HalfArc(alt, lat, decl); return h is null ? null : noon + h; }
        return new Events(
            Fajr: Before(-17.7),
            Sunrise: Before(-0.833),
            Dhuhr: noon,
            Asr: After(asrAlt),
            Sunset: After(-0.833),
            Maghrib: After(-4.5),
            Isha: After(-14));
    }

    /// <summary>
    /// Instants (ms since epoch, UTC) for the calendar date y-m-d at the place, keyed as <see cref="Day"/>.
    /// A null value means the event does not happen that day (polar day or night).
    /// </summary>
    public static Dictionary<string, long?> InstantsFor(double lat, double lon, int y, int m, int d)
    {
        var t = DayMinutes(lat, lon, y, m, d);
        var baseMs = new DateTimeOffset(y, m, d, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        long? At(double? min) => min is null ? null : baseMs + (long)Math.Round(min.Value * 60000, MidpointRounding.AwayFromZero);

        var next = new DateTimeOffset(y, m, d, 0, 0, 0, TimeSpan.Zero).AddDays(1);
        var nextFajr = DayMinutes(lat, lon, next.Year, next.Month, next.Day).Fajr;
        var nextFajrMs = nextFajr is null
            ? (long?)null
            : next.ToUnixTimeMilliseconds() + (long)Math.Round(nextFajr.Value * 60000, MidpointRounding.AwayFromZero);

        var maghrib = At(t.Maghrib);
        return new Dictionary<string, long?>
        {
            ["imsak"] = At(t.Fajr is null ? null : t.Fajr - 10),
            ["fajr"] = At(t.Fajr),
            ["sunrise"] = At(t.Sunrise),
            ["dhuhr"] = At(t.Dhuhr),
            ["asr"] = At(t.Asr),
            ["sunset"] = At(t.Sunset),
            ["maghrib"] = maghrib,
            ["isha"] = At(t.Isha),
            ["midnight"] = maghrib is null || nextFajrMs is null
                ? null
                : (long)Math.Round((maghrib.Value + nextFajrMs.Value) / 2.0, MidpointRounding.AwayFromZero),
        };
    }

    /// <summary>Calendar date (y, m, d) of an instant in the given IANA time zone.</summary>
    public static (int Y, int M, int D) LocalDate(long ms, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, zone);
        return (local.Year, local.Month, local.Day);
    }

    /// <summary>HH:mm of an instant in the zone.</summary>
    public static string FormatTime(long ms, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, zone);
        return local.ToString("HH:mm");
    }
}
