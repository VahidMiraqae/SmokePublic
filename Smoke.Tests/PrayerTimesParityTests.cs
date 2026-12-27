using Smoke.Data;
using Smoke.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// Expected values are regression fixtures for the places and dates below. The calculation lives in
/// PrayerTimes.cs; these values guard it against drift within one second.
/// </summary>
public sealed class PrayerTimesParityTests
{
    private const long ToleranceMs = 1000;

    [Fact]
    public void Equinox_matches_the_web_calculation()
    {
        var t = PrayerTimes.InstantsFor(40.7128, -74.0060, 2026, 3, 21);
        AssertNear(1774084634709, t["imsak"]);
        AssertNear(1774085234709, t["fajr"]);
        AssertNear(1774090653152, t["sunrise"]);
        AssertNear(1774112589601, t["dhuhr"]);
        AssertNear(1774124956952, t["asr"]);
        AssertNear(1774134526050, t["sunset"]);
        AssertNear(1774135688623, t["maghrib"]);
        AssertNear(1774138733395, t["isha"]);
        AssertNear(1774153607815, t["midnight"]);
    }

    [Fact]
    public void Midsummer_matches_the_web_calculation()
    {
        var t = PrayerTimes.InstantsFor(40.4168, -3.7038, 2026, 6, 21);
        AssertNear(1782009145180, t["imsak"]);
        AssertNear(1782009745180, t["fajr"]);
        AssertNear(1782017089403, t["sunrise"]);
        AssertNear(1782044198369, t["dhuhr"]);
        AssertNear(1782058575710, t["asr"]);
        AssertNear(1782071307334, t["sunset"]);
        AssertNear(1782072706393, t["maghrib"]);
        AssertNear(1782076762771, t["isha"]);
        AssertNear(1782084433390, t["midnight"]);
    }

    [Fact]
    public void High_latitude_midsummer_has_no_twilight_events()
    {
        // A high-latitude city, 21 June: the sun never sets far enough for Fajr, Maghrib or Isha.
        var t = PrayerTimes.InstantsFor(69.6492, 18.9553, 2026, 6, 21);
        Assert.Null(t["imsak"]);
        Assert.Null(t["fajr"]);
        Assert.Null(t["sunrise"]);
        Assert.Null(t["sunset"]);
        Assert.Null(t["maghrib"]);
        Assert.Null(t["isha"]);
        Assert.Null(t["midnight"]);
        AssertNear(1782038760185, t["dhuhr"]);
        AssertNear(1782057465509, t["asr"]);
    }

    [Fact]
    public void Every_day_key_is_present()
    {
        var t = PrayerTimes.InstantsFor(48.8566, 2.3522, 2026, 11, 28);
        foreach (var (key, _) in PrayerTimes.Day)
        {
            Assert.True(t.ContainsKey(key), $"missing {key}");
        }
    }

    [Fact]
    public void Local_date_and_time_use_the_city_zone()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        // 2026-03-20 22:00 in Berlin (UTC+1) is 2026-03-20 21:00 UTC.
        var ms = new DateTimeOffset(2026, 3, 20, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        Assert.Equal((2026, 3, 20), PrayerTimes.LocalDate(ms, zone));
        Assert.Equal("22:00", PrayerTimes.FormatTime(ms, zone));
    }

    private static void AssertNear(long expected, long? actual)
    {
        Assert.NotNull(actual);
        Assert.InRange(actual!.Value, expected - ToleranceMs, expected + ToleranceMs);
    }

    private static void AssertNear(long? expected, long? actual)
    {
        if (expected is null)
        {
            Assert.Null(actual);
            return;
        }
        AssertNear(expected.Value, actual);
    }
}
