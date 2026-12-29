using Smoke.Services;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// TopBarStore is process-wide, so these tests clear it first. xUnit runs the tests of one class one at a time.
/// </summary>
public sealed class TopBarStoreTests
{
    public TopBarStoreTests() => TopBarStore.Clear();

    private static TopBarIndicator Indicator(string key, TopBarMotion motion = TopBarMotion.Steady, DateTime? expires = null) =>
        new(Key: key, Owner: key.Split('.')[0], Shape: TopBarShape.Circle, Severity: TopBarSeverity.Info,
            Motion: motion, Label: "label", Detail: null, Route: "/x", ExpiresAt: expires, UpdatedAt: DateTime.Now);

    [Fact]
    public void Set_adds_then_replaces_by_key()
    {
        TopBarStore.Set(Indicator("app.one"));
        TopBarStore.Set(Indicator("app.one", TopBarMotion.Blink));

        var items = TopBarStore.Snapshot();
        Assert.Single(items);
        Assert.Equal(TopBarMotion.Blink, items[0].Motion);
    }

    [Fact]
    public void Acknowledge_stops_motion_and_records_the_time()
    {
        TopBarStore.Set(Indicator("app.one", TopBarMotion.Pulse));

        Assert.True(TopBarStore.Acknowledge("app.one"));

        var item = TopBarStore.Find("app.one")!;
        Assert.Equal(TopBarMotion.Steady, item.Motion);
        Assert.NotNull(item.AckedAt);
    }

    [Fact]
    public void Acknowledge_of_unknown_key_returns_false()
    {
        Assert.False(TopBarStore.Acknowledge("app.missing"));
    }

    [Fact]
    public void SetProgress_changes_only_the_ring()
    {
        TopBarStore.Set(Indicator("app.one", TopBarMotion.Pulse));
        var before = TopBarStore.Find("app.one")!;

        Assert.True(TopBarStore.SetProgress("app.one", 40));

        var item = TopBarStore.Find("app.one")!;
        Assert.Equal(40, item.Progress);
        Assert.Equal(before.Motion, item.Motion);
        Assert.Equal(before.UpdatedAt, item.UpdatedAt);
    }

    [Fact]
    public void A_new_set_clears_the_acknowledgement()
    {
        TopBarStore.Set(Indicator("app.one", TopBarMotion.Pulse));
        TopBarStore.Acknowledge("app.one");

        TopBarStore.Set(Indicator("app.one", TopBarMotion.Pulse));

        Assert.Null(TopBarStore.Find("app.one")!.AckedAt);
    }

    [Fact]
    public void Expired_indicators_are_left_out_and_swept()
    {
        TopBarStore.Set(Indicator("app.gone", expires: DateTime.Now.AddSeconds(-1)));
        TopBarStore.Set(Indicator("app.kept"));

        Assert.Equal(new[] { "app.kept" }, TopBarStore.Snapshot().Select(i => i.Key));
        Assert.True(TopBarStore.Sweep());
        Assert.Null(TopBarStore.Find("app.gone"));
    }

    [Fact]
    public void ClearMessages_keeps_indicators()
    {
        TopBarStore.Set(Indicator("app.one"));
        TopBarStore.AddMessage("hello", TopBarSeverity.Info);

        TopBarStore.ClearMessages();

        Assert.Equal(new[] { "app.one" }, TopBarStore.Snapshot().Select(i => i.Key));
    }

    [Fact]
    public void Legacy_messages_are_capped_at_twenty_and_indicators_are_not_trimmed()
    {
        TopBarStore.Set(Indicator("app.one"));
        for (var i = 0; i < 25; i++) TopBarStore.AddMessage($"m{i}", TopBarSeverity.Info);

        var items = TopBarStore.Snapshot();
        Assert.Equal(20, items.Count(i => i.Owner == "message"));
        Assert.Single(items, i => i.Key == "app.one");
        Assert.Equal("m24", items.Last().Label);
    }

    [Fact]
    public void The_strip_shows_only_the_owners_turned_on_for_it_with_their_colour_by_name()
    {
        TopBarStore.Set(Indicator("strip-test.one"));
        TopBarStore.Set(Indicator("strip-other.one"));
        try
        {
            Assert.Empty(TopBarStore.StripSnapshot());
            TopBarStore.SetStrip("strip-test", true);
            Assert.Equal("strip-test.one", Assert.Single(TopBarStore.StripSnapshot()).Key);

            var answer = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(new Smoke.Web.Controllers.TopBarController().GetStrip()).Value;
            Assert.Contains("\"severity\":\"Info\"", System.Text.Json.JsonSerializer.Serialize(answer));
        }
        finally { TopBarStore.SetStrip("strip-test", false); }
        Assert.Empty(TopBarStore.StripSnapshot());
    }
}
