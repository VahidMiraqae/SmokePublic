using System.Text.Json;

namespace Smoke.Sync;

/// <summary>A deleted item: its id and when it was deleted. It is kept so the deletion reaches the other PCs.</summary>
public sealed class Tombstone
{
    public string Id { get; set; } = string.Empty;
    public DateTime Utc { get; set; }
}

/// <summary>A normal, temporary miss (data or GitHub changed mid-sync). The next sync retries; it is not shown as an error.</summary>
public sealed class SyncRetryException : InvalidOperationException
{
    public SyncRetryException(string message) : base(message) { }
}

/// <summary>What a mergeable section holds: its live items and the deletions made.</summary>
public sealed class Snapshot<T>
{
    public List<T> Items { get; set; } = new();
    public List<Tombstone> Deleted { get; set; } = new();
}

/// <summary>
/// Merges two copies of a section that keeps deletions. An item deleted after its last edit stays deleted; an item
/// edited after the deletion comes back. Each id is decided once, so the merge is the same whichever PC runs it.
/// </summary>
public static class SyncMerge
{
    public static Snapshot<T> Merge<T>(Snapshot<T> a, Snapshot<T> b, Func<T, string> id, Func<T, DateTime> utc)
    {
        var deleted = new Dictionary<string, DateTime>();
        foreach (var t in a.Deleted.Concat(b.Deleted))
            if (!deleted.TryGetValue(t.Id, out var at) || t.Utc > at) deleted[t.Id] = t.Utc;

        // On equal times the first copy (a) wins.
        var items = new Dictionary<string, T>();
        var order = new List<string>();
        foreach (var item in a.Items.Concat(b.Items))
        {
            var key = id(item);
            if (!items.TryGetValue(key, out var have)) { items[key] = item; order.Add(key); }
            else if (utc(item) > utc(have)) items[key] = item;
        }

        var result = new Snapshot<T>();
        foreach (var key in order)
        {
            var item = items[key];
            if (deleted.TryGetValue(key, out var at) && utc(item) <= at) continue;
            result.Items.Add(item);
        }
        foreach (var (key, at) in deleted)
        {
            if (!items.TryGetValue(key, out var item) || utc(item) <= at)
                result.Deleted.Add(new Tombstone { Id = key, Utc = at });
        }
        return result;
    }

    /// <summary>Reads a section's text. A plain list is read as items with no deletions, the format before deletions were kept.</summary>
    public static Snapshot<T> Parse<T>(string text)
    {
        var t = text.Trim();
        if (t is "" or "null") return new Snapshot<T>();
        if (t.StartsWith('[')) return new Snapshot<T> { Items = JsonSerializer.Deserialize<List<T>>(t) ?? new List<T>() };
        return JsonSerializer.Deserialize<Snapshot<T>>(t) ?? new Snapshot<T>();
    }
}
