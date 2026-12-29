using System.Text.Json;

namespace Smoke.Data;

/// <summary>A deleted item, kept until it is restored or deleted for good. Item is the record as it was stored.</summary>
public sealed class TrashEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public DateTime DeletedUtc { get; set; } = DateTime.UtcNow;
    public JsonElement Item { get; set; }
}

/// <summary>Deleted notes, shortcuts, secrets, snippets and todos, kept in the workspace's stored data until restored or emptied.</summary>
public static class TrashStore
{
    private static readonly StoredList<TrashEntry> Stored = new(Smoke.Storage.RootDocuments.TrashKey);

    public static List<TrashEntry> All() => Stored.Read().OrderByDescending(e => e.DeletedUtc).ToList();

    public static TrashEntry? Find(string id) => Stored.Read().FirstOrDefault(e => e.Id == id);

    /// <summary>Keeps a copy of a deleted record. Throws if it cannot be saved, so the caller can keep the record.</summary>
    public static TrashEntry Add(string kind, string label, object item) =>
        AddMany([(kind, label, JsonSerializer.SerializeToElement(item))])[0];

    public static List<TrashEntry> AddMany(IEnumerable<(string Kind, string Label, JsonElement Item)> items)
    {
        var added = items.Select(i => new TrashEntry { Kind = i.Kind, Label = i.Label, Item = i.Item.Clone() }).ToList();
        Stored.Change(list => list.AddRange(added));
        return added;
    }

    /// <summary>Adds the entries of a backup file that are not here already. Returns how many were added.</summary>
    public static int Merge(IEnumerable<TrashEntry> entries)
    {
        var added = 0;
        Stored.Change(list =>
        {
            var have = list.Select(e => e.Id).ToHashSet();
            var fresh = entries.Where(e => !string.IsNullOrEmpty(e.Id) && have.Add(e.Id)).ToList();
            list.AddRange(fresh);
            added = fresh.Count;
        });
        return added;
    }

    public static void Remove(string id) => Stored.Change(list => list.RemoveAll(e => e.Id == id));

    public static void Clear() => Stored.Change(list => list.Clear());
}
