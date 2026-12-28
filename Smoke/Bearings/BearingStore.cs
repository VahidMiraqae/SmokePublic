using System.Text.Json;
using Smoke.Storage;

namespace Smoke.Bearings;

/// <summary>A bearing the user kept.</summary>
public sealed record ShortlistEntry(string Id, string Designation, string Note, DateTime AddedUtc);

/// <summary>The shortlist of the Bearings page, in the order the bearings were kept.</summary>
public sealed class BearingStore
{
    public const string Key = "smoke.bearings.shortlist";

    private readonly IKvStore _kv;

    public BearingStore() : this(Smoke.Data.KvStore.Shared) { }

    internal BearingStore(IKvStore store) => _kv = store;

    public List<ShortlistEntry> All()
    {
        var (value, _) = _kv.Get(Key);
        return value.ValueKind == JsonValueKind.Array ? value.Deserialize<List<ShortlistEntry>>(JsonSerializerOptions.Web) ?? [] : [];
    }

    /// <summary>Keeps a bearing, or changes the note of one that is kept already. Null when the catalogue has no such bearing.</summary>
    public ShortlistEntry? Keep(string? id, string? note)
    {
        if (BearingCatalog.Find(id) is not { } bearing) return null;
        ShortlistEntry? kept = null;
        Change(list =>
        {
            var at = list.FindIndex(e => e.Id == bearing.Id);
            // Keeping it again without a note leaves the note that is there.
            kept = at < 0 ? new ShortlistEntry(bearing.Id, bearing.Designation, note?.Trim() ?? "", DateTime.UtcNow)
                : list[at] with { Note = note?.Trim() ?? list[at].Note };
            if (at < 0) list.Add(kept); else list[at] = kept;
        });
        return kept;
    }

    public void Remove(string id) => Change(list => list.RemoveAll(e => e.Id == id));

    // Text that cannot be read makes this throw before anything is saved over it.
    private void Change(Action<List<ShortlistEntry>> change) => _kv.Update(Key, stored =>
    {
        var list = stored is null ? [] : JsonSerializer.Deserialize<List<ShortlistEntry>>(stored, JsonSerializerOptions.Web) ?? [];
        change(list);
        return JsonSerializer.Serialize(list, JsonSerializerOptions.Web);
    });
}
