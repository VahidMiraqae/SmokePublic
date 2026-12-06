using Smoke.Sync;
using Xunit;

namespace Smoke.Tests;

/// <summary>A deletion must reach the other PC, and an edit made after a deletion must bring the item back.</summary>
public sealed class SyncMergeTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private sealed class Item
    {
        public string Id { get; set; } = string.Empty;
        public DateTime Utc { get; set; }
    }

    private static Snapshot<Item> Snap(params Item[] items) => new() { Items = items.ToList() };

    private static Item I(string id, int minutes) => new() { Id = id, Utc = T0.AddMinutes(minutes) };

    private static Snapshot<Item> Merge(Snapshot<Item> a, Snapshot<Item> b) =>
        SyncMerge.Merge(a, b, i => i.Id, i => i.Utc);

    [Fact]
    public void Items_on_either_side_are_kept()
    {
        var merged = Merge(Snap(I("a", 1)), Snap(I("b", 1)));
        Assert.Equal(new[] { "a", "b" }, merged.Items.Select(i => i.Id).OrderBy(x => x));
        Assert.Empty(merged.Deleted);
    }

    [Fact]
    public void A_deletion_on_one_side_removes_the_item_from_the_other()
    {
        var deletedHere = new Snapshot<Item> { Deleted = { new Tombstone { Id = "a", Utc = T0.AddMinutes(5) } } };
        var merged = Merge(deletedHere, Snap(I("a", 1)));
        Assert.Empty(merged.Items);
        Assert.Equal("a", Assert.Single(merged.Deleted).Id);
    }

    [Fact]
    public void An_edit_after_the_deletion_brings_the_item_back()
    {
        var deletedHere = new Snapshot<Item> { Deleted = { new Tombstone { Id = "a", Utc = T0.AddMinutes(5) } } };
        var merged = Merge(deletedHere, Snap(I("a", 9)));
        Assert.Equal("a", Assert.Single(merged.Items).Id);
        Assert.Empty(merged.Deleted);
    }

    [Fact]
    public void The_newer_copy_of_an_item_wins()
    {
        var older = Snap(new Item { Id = "a", Utc = T0.AddMinutes(1) });
        var newer = Snap(new Item { Id = "a", Utc = T0.AddMinutes(2) });
        Assert.Equal(T0.AddMinutes(2), Assert.Single(Merge(older, newer).Items).Utc);
        Assert.Equal(T0.AddMinutes(2), Assert.Single(Merge(newer, older).Items).Utc);
    }

    [Fact]
    public void Merging_twice_changes_nothing()
    {
        var a = new Snapshot<Item> { Items = { I("a", 1) }, Deleted = { new Tombstone { Id = "x", Utc = T0 } } };
        var b = Snap(I("b", 2), I("x", 1));
        var once = Merge(a, b);
        var twice = Merge(once, once);
        Assert.Equal(once.Items.Select(i => i.Id).OrderBy(x => x), twice.Items.Select(i => i.Id).OrderBy(x => x));
        Assert.Equal(once.Deleted.Select(t => t.Id), twice.Deleted.Select(t => t.Id));
    }

    [Fact]
    public void A_plain_list_from_before_deletions_is_read_as_items()
    {
        var parsed = SyncMerge.Parse<Item>("[{\"Id\":\"a\",\"Utc\":\"2026-01-01T00:00:00Z\"}]");
        Assert.Equal("a", Assert.Single(parsed.Items).Id);
        Assert.Empty(parsed.Deleted);
    }
}
