using Smoke.Bearings;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

public sealed class BearingMatcherTests
{
    private static IReadOnlyList<Bearing> Catalog => BearingCatalog.All;

    [Fact]
    public void The_catalogue_is_consistent()
    {
        Assert.Equal(22, Catalog.Count);
        Assert.Equal(Catalog.Count, Catalog.Select(b => b.Id).Distinct().Count());
        // The bore code of a designation: 00 to 03 are fixed, from 04 on it is the bore divided by five.
        var small = new Dictionary<string, int> { ["00"] = 10, ["01"] = 12, ["02"] = 15, ["03"] = 17 };
        Assert.All(Catalog, b =>
        {
            var code = b.Id[2..];
            Assert.Equal(small.TryGetValue(code, out var bore) ? bore : int.Parse(code) * 5, b.Bore);
            Assert.Equal(b.Id[..2], b.Series);
            Assert.True(b.OuterDiameter > b.Bore && b.Width < b.OuterDiameter - b.Bore);
        });
        foreach (var series in Catalog.GroupBy(b => b.Series))
            Assert.Equal(series.OrderBy(b => b.Bore).Select(b => (b.OuterDiameter, b.Width)), series.Select(b => (b.OuterDiameter, b.Width)).Order());
        // For one bore the medium series is the larger bearing.
        Assert.All(Catalog.GroupBy(b => b.Bore), g => Assert.True(g.Single(b => b.Series == "63").OuterDiameter > g.Single(b => b.Series == "62").OuterDiameter));
    }

    [Fact]
    public void A_bore_gives_both_series_with_reasons_and_the_smaller_first()
    {
        var found = BearingMatcher.Recommend(Catalog, new BearingNeeds(BoreMin: 20, BoreMax: 20));
        Assert.Equal(["6204", "6304"], found.Select(s => s.Bearing.Id));
        Assert.All(found, s => Assert.Contains("Bore 20 mm fits", s.Reasons));
        Assert.True(found[0].Score > found[1].Score);
        Assert.Empty(BearingMatcher.Notes(Catalog, new BearingNeeds(BoreMin: 20, BoreMax: 20)));
    }

    [Fact]
    public void Limits_leave_out_what_is_larger()
    {
        var found = BearingMatcher.Recommend(Catalog, new BearingNeeds(BoreMin: 20, OdMax: 52, WidthMax: 14.5));
        Assert.Equal("6204", Assert.Single(found).Bearing.Id);
        Assert.Contains("Width 14 mm is within 14.5 mm", found[0].Reasons);
    }

    [Fact]
    public void An_unknown_rating_neither_passes_nor_fails()
    {
        var row = Catalog[0];
        Bearing[] rows = [row with { Id = "unknown" }, row with { Id = "enough", DynamicLoadC = 6 }, row with { Id = "weak", DynamicLoadC = 4 }];
        var found = BearingMatcher.Recommend(rows, new BearingNeeds(LoadMin: 5));
        Assert.Equal(["enough", "unknown"], found.Select(s => s.Bearing.Id));
        Assert.Contains("Dynamic load rating 6 kN covers 5 kN", found[0].Reasons);
        Assert.Contains(found[1].Reasons, r => r.StartsWith("Dynamic load rating is unknown"));
    }

    [Fact]
    public void A_speed_can_be_met_with_oil()
    {
        Bearing[] rows = [Catalog[0] with { LimitingSpeedGrease = 10000, LimitingSpeedOil = 15000 }];
        Assert.Single(BearingMatcher.Filter(rows, new BearingNeeds(SpeedMin: 12000)));
        Assert.Empty(BearingMatcher.Filter(rows, new BearingNeeds(SpeedMin: 16000)));
    }

    [Fact]
    public void Nothing_found_says_what_to_relax()
    {
        var noBore = BearingMatcher.Notes(Catalog, new BearingNeeds(BoreMin: 23, BoreMax: 23));
        Assert.Contains(noBore, n => n.Contains("no bearing in the local catalogue has that bore") && n.Contains("20, 25"));

        var tooSmall = BearingMatcher.Notes(Catalog, new BearingNeeds(BoreMin: 20, BoreMax: 20, OdMax: 40));
        Assert.Contains("Without the largest outside diameter, 2 bearings match.", tooSmall);
        Assert.DoesNotContain(tooSmall, n => n.Contains("no bearing in the local catalogue"));

        Assert.Equal(["The smallest bore is larger than the largest bore."], BearingMatcher.Notes(Catalog, new BearingNeeds(BoreMin: 30, BoreMax: 20)));
    }

    [Theory]
    [InlineData("6204", 1)]
    [InlineData("skf", 22)]
    [InlineData("nobody", 0)]
    public void Text_finds_a_designation_or_a_vendor(string text, int count) =>
        Assert.Equal(count, BearingMatcher.Filter(Catalog, new BearingNeeds(Q: text)).Count);

    [Fact]
    public void The_shortlist_keeps_its_order_and_survives_a_reload()
    {
        var root = Path.Combine(Path.GetTempPath(), "smoke-bearings-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var kv = KvStores.Open(root))
            {
                var store = new BearingStore(kv);
                store.Keep("6305", "gearbox");
                store.Keep("6204", null);
                store.Keep("6305", "gearbox, output side");
                store.Keep("6305", null); // Keep pressed again
                Assert.Null(store.Keep("9999", "x"));
            }
            using (var kv = KvStores.Open(root))
            {
                var store = new BearingStore(kv);
                Assert.Equal([("6305", "gearbox, output side"), ("6204", "")], store.All().Select(e => (e.Id, e.Note)));
                Assert.Contains("\"addedUtc\"", kv.Get(BearingStore.Key).Value.GetRawText());
                store.Remove("6305");
                Assert.Equal("6204", Assert.Single(store.All()).Designation);
            }
        }
        finally { try { Directory.Delete(root, recursive: true); } catch (IOException) { } }
    }
}
