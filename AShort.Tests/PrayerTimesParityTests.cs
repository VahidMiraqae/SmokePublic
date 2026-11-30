using AShort.Data;
using AShort.Services;
using Xunit;

namespace AShort.Tests;

/// <summary>
/// Expected values are the times the former web calculation (prayerTimes.js) produced for the same place and date.
/// The calculation now lives only in PrayerTimes.cs; these values guard it against drift within one second.
/// </summary>
public sealed class PrayerTimesParityTests
{
    private const long ToleranceMs = 1000;

    [Fact]
    public void Tehran_equinox_matches_the_web_calculation()
    {
        var t = PrayerTimes.InstantsFor(35.6892, 51.3890, 2026, 3, 21);
        AssertNear(1774054953236, t["imsak"]);
        AssertNear(1774055553236, t["fajr"]);
        AssertNear(1774060587974, t["sunrise"]);
        AssertNear(1774082494801, t["dhuhr"]);
        AssertNear(1774094944288, t["asr"]);
        AssertNear(1774104401628, t["sunset"]);
        AssertNear(1774105486222, t["maghrib"]);
        AssertNear(1774108317491, t["isha"]);
        AssertNear(1774123673770, t["midnight"]);
    }

    [Fact]
    public void Mashhad_midsummer_matches_the_web_calculation()
    {
        var t = PrayerTimes.InstantsFor(36.2605, 59.6168, 2026, 6, 21);
        AssertNear(1781995569581, t["imsak"]);
        AssertNear(1781996169581, t["fajr"]);
        AssertNear(1782002665339, t["sunrise"]);
        AssertNear(1782029001425, t["dhuhr"]);
        AssertNear(1782042827508, t["asr"]);
        AssertNear(1782055337511, t["sunset"]);
        AssertNear(1782056623174, t["maghrib"]);
        AssertNear(1782060241274, t["isha"]);
        AssertNear(1782069603718, t["midnight"]);
    }

    [Fact]
    public void High_latitude_midsummer_has_no_twilight_events()
    {
        // Tromsø, 21 June: the sun never sets far enough for Fajr, Maghrib or Isha.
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
        var t = PrayerTimes.InstantsFor(29.5926, 52.5836, 2026, 11, 28);
        foreach (var (key, _) in PrayerTimes.Day)
        {
            Assert.True(t.ContainsKey(key), $"missing {key}");
        }
    }

    [Fact]
    public void Local_date_and_time_use_the_city_zone()
    {
        var tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
        // 2026-03-21 00:30 in Tehran (UTC+3:30) is 2026-03-20 21:00 UTC.
        var ms = new DateTimeOffset(2026, 3, 20, 21, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        Assert.Equal((2026, 3, 21), PrayerTimes.LocalDate(ms, tehran));
        Assert.Equal("00:30", PrayerTimes.FormatTime(ms, tehran));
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
