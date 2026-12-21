using System.IO;
using System.Text.Json;
using Smoke.Notes;
using Smoke.Shortcuts;
using Smoke.Storage;

namespace Smoke.Data;

/// <summary>
/// One kind of item that can travel out of the workspace in use: what the page calls it, the stored key holding it,
/// whether a store owns it, and - when the key holds a document rather than the list itself - the field of that
/// document holding the items. A store-owned kind (a note, a shortcut) is taken out through that store, so the
/// deletion is the one the page's own delete performs - into the trash, with its tombstone. A plain stored list is
/// only written here; its page removes the item itself, because that page holds the list and knows what removing
/// one of its rows means.
/// </summary>
public sealed record ItemKind(string Id, string Label, string Key, bool ThroughStore = true, string? Path = null);

/// <summary>
/// Copies or moves one item - a single note, a single shortcut - from the workspace in use into another workspace on
/// this PC. <see cref="WorkspaceTransfer"/> moves whole stored items between workspaces from the Settings page; this is
/// the same idea for one item, reached from that item's own menu.
///
/// The item is read out of the workspace in use through its store, so a move goes the way the page's own delete goes
/// (into that workspace's trash, with its tombstone) rather than by rewriting a document behind the store's back. The
/// other workspace is not open in this process, so its document is written straight to its store: nothing here holds an
/// older copy that could write back over it, and the workspace in use does not change, so no restart is needed.
///
/// A copy is given its own id, so copying an item twice - or copying one that is already there - cannot collide with
/// or overwrite a row the other workspace already holds. A move keeps the id, and is refused when that workspace
/// already holds one with it.
/// </summary>
public static class ItemTransfer
{
    /// <summary>
    /// The kinds that can travel. Adding a store-owned kind is a line here plus its removal below; adding a plain
    /// stored list is one line, and its page does the removal (issue #39). The turns state and the multitask store
    /// keep their items inside a document of their own, so those say which field holds them. A copy carries the item
    /// exactly as it stands: a rotation copied elsewhere still names the people it named here, and a copied timer
    /// keeps its remaining time. Remapping references is not part of travel.
    /// </summary>
    private static readonly ItemKind[] Kinds =
    {
        new("note", "note", RootDocuments.NotesKey),
        new("shortcut", "shortcut", RootDocuments.ShortcutsKey),
        new("snippet", "snippet", "smoke.snippets", ThroughStore: false),
        new("todo", "todo", "smoke.todos", ThroughStore: false),
        new("bankCard", "bank card", "smoke.bankCards", ThroughStore: false),
        new("httpRequest", "saved request", "smoke.http.saved", ThroughStore: false),
        new("timer", "timer", "smoke.timers", ThroughStore: false),
        new("stopwatch", "stopwatch", "smoke.stopwatches", ThroughStore: false),
        new("clockZone", "clock zone", "smoke.clocks.zones", ThroughStore: false),
        new("turnPerson", "person", "smoke.turns", ThroughStore: false, Path: "People"),
        new("turnRotation", "rotation", "smoke.turns", ThroughStore: false, Path: "Rotations"),
        new("prayerCard", "prayer card", "smoke.prayer.cards", ThroughStore: false),
        new("multitask", "multitask", "smoke.multitask", ThroughStore: false, Path: "items"),
    };

    public static IReadOnlyList<ItemKind> All() => Kinds;

    /// <summary>
    /// Puts one item into another workspace, and removes it from this one when <paramref name="move"/> is set.
    /// Throws InvalidOperationException for an unknown kind, an unknown item, a read-only item being moved, or a
    /// target that cannot take it.
    /// </summary>
    public static ItemKind Transfer(string kindId, string itemId, string toId, bool move, NotesStore notes, ShortcutStore shortcuts)
    {
        var kind = Kinds.FirstOrDefault(k => string.Equals(k.Id, kindId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Unknown item. Use one of: {string.Join(", ", Kinds.Select(k => k.Id))}.");
        if (string.IsNullOrWhiteSpace(itemId)) throw new InvalidOperationException("Which item should travel?");

        var target = RequireTarget(toId);
        var id = itemId.Trim();
        var element = Find(ItemsOf(KvStore.Get(kind.Key).Value, kind), id)
            ?? throw new InvalidOperationException("That item is not in the workspace in use.");

        // Read before writing: a move that cannot take the item out must not leave a copy behind first.
        if (move && IsReadOnly(element))
            throw new InvalidOperationException($"That {kind.Label} was shared read-only, so it cannot be moved out of this workspace.");

        WriteInto(target, kind, element, move);
        // A plain stored list is left to its page: it holds the list in memory and would write it back over this.
        if (move && kind.ThroughStore) RemoveHere(kind, id, notes, shortcuts);
        return kind;
    }

    /// <summary>
    /// The id an element carries, or null when it has none. An item stored as a bare string - a clock zone - is its
    /// own id, and the turns state writes its ids with a capital, so the field is matched whatever case it has.
    /// </summary>
    private static string? IdOf(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String) return element.GetString();
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var field in element.EnumerateObject())
            if (string.Equals(field.Name, "id", StringComparison.OrdinalIgnoreCase) && field.Value.ValueKind == JsonValueKind.String)
                return field.Value.GetString();
        return null;
    }

    private static bool IsReadOnly(JsonElement element) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("readOnly", out var flag)
        && flag.ValueKind == JsonValueKind.True;

    /// <summary>The element with that id in a stored list, or null when the list is missing or holds no such item.</summary>
    private static JsonElement? Find(JsonElement value, string id)
    {
        if (value.ValueKind != JsonValueKind.Array) return null;
        foreach (var element in value.EnumerateArray())
            if (string.Equals(IdOf(element), id, StringComparison.Ordinal)) return element;
        return null;
    }

    /// <summary>
    /// The list a kind's items live in. Most keys hold the list themselves; a key holding a document of its own - the
    /// turns state, which keeps its people and its rotations side by side, or the multitask store, which keeps its
    /// items inside the view it is showing - names the field holding them. A document with no such field holds no
    /// items, which reads as nothing rather than as an error.
    /// </summary>
    private static JsonElement ItemsOf(JsonElement document, ItemKind kind)
    {
        if (string.IsNullOrWhiteSpace(kind.Path)) return document;
        return document.ValueKind == JsonValueKind.Object && document.TryGetProperty(kind.Path, out var items) ? items : default;
    }

    /// <summary>Puts the list back where it was read from, so the rest of the document is left as it was.</summary>
    private static JsonElement WithItems(JsonElement document, ItemKind kind, List<JsonElement> items)
    {
        if (string.IsNullOrWhiteSpace(kind.Path)) return JsonSerializer.SerializeToElement(items);
        var fields = document.ValueKind switch
        {
            JsonValueKind.Object => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(document.GetRawText()) ?? new Dictionary<string, JsonElement>(),
            // No document of this kind there yet, so the field is all that goes into it.
            JsonValueKind.Null or JsonValueKind.Undefined => new Dictionary<string, JsonElement>(),
            // A document that is not a place for the list is left alone rather than replaced by the one item.
            _ => throw new InvalidOperationException($"The {kind.Label}s in that workspace are not a list, so nothing was written."),
        };
        fields[kind.Path!] = JsonSerializer.SerializeToElement(items);
        return JsonSerializer.SerializeToElement(fields);
    }

    /// <summary>
    /// Adds the item to the other workspace's document. A workspace whose documents are still loose files is brought
    /// into its store first, which is what its own Smoke would do when it is opened.
    /// </summary>
    private static void WriteInto(string toId, ItemKind kind, JsonElement element, bool move)
    {
        var root = DataWorkspaces.LocalRootFor(toId);
        if (!Directory.Exists(root))
            throw new InvalidOperationException("That workspace has no folder on this PC yet: open it once first.");

        var store = KvStores.Open(root);
        try
        {
            RootDocuments.ImportAll(store, root);

            var (value, _) = store.Get(kind.Key);
            var stored = ItemsOf(value, kind);
            var items = stored.ValueKind switch
            {
                JsonValueKind.Array => stored.EnumerateArray().ToList(),
                // Nothing stored yet: the workspace simply has no items of this kind.
                JsonValueKind.Null or JsonValueKind.Undefined => new List<JsonElement>(),
                // A document that is not a list is left alone rather than replaced by the one item.
                _ => throw new InvalidOperationException($"The {kind.Label}s in that workspace are not a list, so nothing was written."),
            };

            // A move keeps its id and a copy takes a new one, so neither can land on a row the other workspace
            // already holds. An item stored as a bare string - a clock zone - is named by that string and cannot
            // take another, so WithNewId refuses a copy of one with a plain message; moving one still works.
            var copy = move ? element : WithNewId(element);
            if (IdOf(copy) is not null && items.Any(i => string.Equals(IdOf(i), IdOf(copy), StringComparison.Ordinal)))
                throw new InvalidOperationException("That workspace already holds an item with this id.");
            items.Add(copy);

            store.Put(kind.Key, WithItems(value, kind, items));
        }
        finally { store.Dispose(); }
    }

    /// <summary>The same item under a new id, so a copy never lands on a row the other workspace already has.</summary>
    private static JsonElement WithNewId(JsonElement element)
    {
        // A bare string - a clock zone - is named by that string and cannot be given another, so a copy of one is
        // refused here with a plain message rather than failing to parse.
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("That item is stored as a plain value, so a copy cannot be given its own id - move it instead.");
        Dictionary<string, JsonElement> fields;
        try
        {
            fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(element.GetRawText()) ?? new();
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("That item could not be read.");
        }
        // The new id goes under the name the item already writes its id under: the turns state writes "Id".
        var name = fields.Keys.FirstOrDefault(k => string.Equals(k, "id", StringComparison.OrdinalIgnoreCase)) ?? "id";
        fields[name] = JsonSerializer.SerializeToElement(Guid.NewGuid().ToString("N"));
        return JsonSerializer.SerializeToElement(fields);
    }

    /// <summary>Takes the item out of the workspace in use, through the store that owns it, so it lands in that trash.</summary>
    private static void RemoveHere(ItemKind kind, string itemId, NotesStore notes, ShortcutStore shortcuts)
    {
        switch (kind.Id)
        {
            case "note":
                if (!notes.Delete(itemId)) throw new InvalidOperationException("That note is already gone from this workspace.");
                break;
            case "shortcut":
                shortcuts.Remove(itemId);
                break;
        }
    }

    // Only this PC's own workspaces can take part, and never the one in use: its item is already here.
    private static string RequireTarget(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("Choose the workspace to put it in.");
        if (!DataWorkspaces.All().Any(w => w.Id == id)) throw new InvalidOperationException("Unknown workspace.");
        if (id == DataWorkspaces.ActiveId) throw new InvalidOperationException("That is the workspace in use already.");
        return id;
    }
}