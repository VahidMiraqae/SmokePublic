using System.IO;
using System.Text.Json;

namespace AShort.Data;

/// <summary>A deleted item, kept until it is restored or deleted for good. Item is the record as it was stored.</summary>
public sealed class TrashEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public DateTime DeletedUtc { get; set; } = DateTime.UtcNow;
    public JsonElement Item { get; set; }
}

/// <summary>Deleted notes, shortcuts, secrets, snippets and todos, kept in %LocalAppData%\AShort\trash.json until restored or emptied.</summary>
public static class TrashStore
{
    private static readonly string FilePath = Path.Combine(AppDir.Root, "trash.json");
    private static readonly object Lock = new();
    private static List<TrashEntry>? _items;

    private static List<TrashEntry> Items()
    {
        if (_items != null) return _items;
        try { _items = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<TrashEntry>>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch (JsonException) { JsonFile.SetAside(FilePath); _items = new(); }
        return _items;
    }

    public static List<TrashEntry> All()
    {
        lock (Lock) return Items().OrderByDescending(e => e.DeletedUtc).ToList();
    }

    public static TrashEntry? Find(string id)
    {
        lock (Lock) return Items().FirstOrDefault(e => e.Id == id);
    }

    /// <summary>Keeps a copy of a deleted record. Throws if the file cannot be written, so the caller can keep the record.</summary>
    public static TrashEntry Add(string kind, string label, object item) =>
        AddMany([(kind, label, JsonSerializer.SerializeToElement(item))])[0];

    public static List<TrashEntry> AddMany(IEnumerable<(string Kind, string Label, JsonElement Item)> items)
    {
        lock (Lock)
        {
            var added = items.Select(i => new TrashEntry { Kind = i.Kind, Label = i.Label, Item = i.Item.Clone() }).ToList();
            Change(list => list.AddRange(added));
            return added;
        }
    }

    public static void Remove(string id)
    {
        lock (Lock) Change(list => list.RemoveAll(e => e.Id == id));
    }

    public static void Clear()
    {
        lock (Lock) Change(list => list.Clear());
    }

    // Applies a change and saves it. If the save fails, the list goes back to what it was, so memory never disagrees with the file.
    private static void Change(Action<List<TrashEntry>> apply)
    {
        var items = Items();
        var before = items.ToList();
        apply(items);
        try { Save(); }
        catch { _items = before; throw; }
    }

    private static void Save() => JsonFile.WriteAtomic(FilePath, JsonSerializer.Serialize(Items()));
}
