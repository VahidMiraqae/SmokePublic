using System.Text.Json;
using AShort.Data;
using Xunit;

namespace AShort.Tests;

public class UsageIndicatorsTests
{
    private static JsonElement Settings(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void Five_hour_left_is_the_unused_share_until_the_reset()
    {
        var now = new DateTime(2026, 11, 29, 12, 0, 0);

        var reading = UsageIndicators.Read(Settings("{\"used\":\"40\",\"time\":\"15:00\"}"), now, TimeSpan.FromHours(5), false);

        Assert.NotNull(reading);
        Assert.Equal(60, reading!.LeftPercent);
        Assert.Equal(new DateTime(2026, 11, 29, 15, 0, 0), reading.ResetAt);
    }

    [Fact]
    public void A_reset_further_away_than_the_window_shows_nothing()
    {
        var now = new DateTime(2026, 11, 29, 12, 0, 0);

        var reading = UsageIndicators.Read(Settings("{\"used\":\"40\",\"time\":\"09:00\"}"), now, TimeSpan.FromHours(5), false);

        Assert.Null(reading);
    }

    [Fact]
    public void Weekly_reset_uses_the_chosen_weekday()
    {
        var sunday = new DateTime(2026, 11, 29, 12, 0, 0);

        var reading = UsageIndicators.Read(Settings("{\"used\":25,\"day\":\"1\",\"time\":\"10:00\"}"), sunday, TimeSpan.FromDays(7), true);

        Assert.NotNull(reading);
        Assert.Equal(75, reading!.LeftPercent);
        Assert.Equal(new DateTime(2026, 11, 30, 10, 0, 0), reading.ResetAt);
    }

    [Fact]
    public void Missing_used_percent_shows_nothing()
    {
        var now = new DateTime(2026, 11, 29, 12, 0, 0);

        var reading = UsageIndicators.Read(Settings("{\"used\":\"\",\"time\":\"15:00\"}"), now, TimeSpan.FromHours(5), false);

        Assert.Null(reading);
    }
}
