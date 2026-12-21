using System.IO;
using System.Text.Json;

using Smoke.Data;
using Smoke.Storage;

namespace Smoke.Notes;

public sealed class Note
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool Pinned { get; set; }
    /// <summary>Images as data URLs.</summary>
    public List<string> Images { get; set; } = new();
    /// <summary>
    /// True when another machine shared this note as read-only: it can be read here, but not changed or deleted.
    /// Set when the share is agreed to, and changed only when its sender changes the mode of that share - never by an edit.
    /// </summary>
    public bool ReadOnly { get; set; }
    /// <summary>
    /// The machine this note came from, when another Smoke shared it: the name its owner gave that machine.
    /// Set once, when the share is agreed to, and never by an edit.
    /// </summary>
    public string SharedFrom { get; set; } = string.Empty;
    /// <summary>The member id of the machine that shared it, so a change here can be sent back to that machine.</summary>
    public string SharedFromId { get; set; } = string.Empty;
    /// <summary>The id of the note on that machine, so its owner knows which of its own notes a change is about.</summary>
    public string SharedSourceId { get; set; } = string.Empty;
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>Keeps notes (text + images) as two stored items of the workspace: <c>notes</c> and <c>notes.deleted</c>.</summary>
/// <remarks>
/// They used to be the loose files <c>notes.json</c> and <c>notes-deleted.json</c> in the workspace root. Those are
/// copied into the store once per instance (see <see cref="Smoke.Storage.KvStores.ImportRootFile"/>) and left where they
/// are as the rollback; they are never written again. Each key holds exactly what its file held - a bare JSON array -
/// and not the <c>{"Items":[..],"Deleted":[..]}</c> shape the sync uses. The sync section named "notes" is built from the
/// in-memory copy (<see cref="Snapshot"/>) and not from the key, so its text, its hash and the file Smoke puts on GitHub
/// are exactly what they were before.
/// </remarks>
public sealed class NotesStore
{
    private const string ItemsKey = RootDocuments.NotesKey;
    private const string DeletedKey = RootDocuments.NotesDeletedKey;

    private readonly Smoke.Storage.IKvStore _kv;

    // Where the two documents used to sit as loose files, next to the store rather than inside its data folder.
    private readonly string _legacyRoot;

    private readonly object _lock = new();
    private readonly List<Note> _items;
    private readonly List<Smoke.Sync.Tombstone> _deleted;

    public NotesStore() : this(Smoke.Data.KvStore.Shared, Smoke.Data.AppDir.Root) { }

    /// <summary>The store the documents live in, and the folder their old files sit in - separate so a test can use a temporary workspace.</summary>
    internal NotesStore(Smoke.Storage.IKvStore store, string legacyRoot)
    {
        _kv = store;
        _legacyRoot = legacyRoot;
        ImportOnce(); // once per instance, never on every read: a later read would replace a newer value with the old file
        _items = Load<Note>(ItemsKey);
        _deleted = Load<Smoke.Sync.Tombstone>(DeletedKey);
    }

    private void ImportOnce()
    {
        _kv.ImportRootFile(ItemsKey, Path.Combine(_legacyRoot, "notes.json"));
        _kv.ImportRootFile(DeletedKey, Path.Combine(_legacyRoot, "notes-deleted.json"));
    }

    /// <summary>Reads one key as the list its file used to hold. Nothing stored, or text that is not a list, gives an empty list.</summary>
    private List<T> Load<T>(string key)
    {
        var (value, _) = _kv.Get(key);
        if (value.ValueKind != JsonValueKind.Array) return new List<T>();
        return JsonSerializer.Deserialize<List<T>>(value.GetRawText()) ?? new List<T>();
    }

    /// <summary>The notes and the deletions made, for the sync.</summary>
    public Smoke.Sync.Snapshot<Note> Snapshot()
    {
        lock (_lock) return Current();
    }

    private Smoke.Sync.Snapshot<Note> Current() => new()
    {
        Items = _items.Select(Clone).ToList(),
        Deleted = _deleted.Select(t => new Smoke.Sync.Tombstone { Id = t.Id, Utc = t.Utc }).ToList(),
    };

    /// <summary>
    /// Replaces the notes and deletions with the merged copy from the sync, but only if they still read as
    /// <paramref name="expected"/> (the text the merge was based on). Returns the stored text.
    /// </summary>
    public string ReplaceFromSync(Smoke.Sync.Snapshot<Note> snapshot, string expected)
    {
        lock (_lock)
        {
            if (JsonSerializer.Serialize(Current()) != expected)
                throw new Smoke.Sync.SyncRetryException("The notes changed while syncing. Smoke tries again on the next sync.");
            var before = Current();
            _items.Clear();
            _items.AddRange(snapshot.Items.Select(Clone));
            _deleted.Clear();
            _deleted.AddRange(snapshot.Deleted);
            try { Save(); }
            catch
            {
                _items.Clear(); _items.AddRange(before.Items);
                _deleted.Clear(); _deleted.AddRange(before.Deleted);
                throw;
            }
            return JsonSerializer.Serialize(Current());
        }
    }

    public IReadOnlyList<Note> GetAll()
    {
        lock (_lock)
            return _items.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.UpdatedUtc).ToList();
    }

    public Note? Find(string id)
    {
        lock (_lock)
            return _items.FirstOrDefault(n => n.Id == id);
    }

    /// <summary>
    /// Sets the read-only flag of the note this machine got when another Smoke shared the item <paramref name="sourceItemId"/>
    /// of its own. The sender can change its mind after the share was agreed, and that is share state, not an edit: the
    /// guard Upsert and Delete have is not in the way, and the note is not marked as changed here - its UpdatedUtc is
    /// left alone, so a flip does not out-rank an edit in a merge; the next sync still carries the flag.
    /// </summary>
    public void SetSharedMode(string sourceItemId, bool readOnly)
    {
        // An empty id would match every note this machine made itself, so it is refused here rather than sweeping them.
        if (string.IsNullOrWhiteSpace(sourceItemId)) return;
        lock (_lock)
        {
            var shared = _items.Where(n => n.SharedSourceId == sourceItemId).ToList();
            foreach (var note in shared) note.ReadOnly = readOnly;
            if (shared.Count > 0) Save();
        }
    }

    public Note? Upsert(string? id, Note input)
    {
        lock (_lock)
        {
            var note = id == null ? null : _items.FirstOrDefault(n => n.Id == id);
            // An update for a missing id must not re-create the note under a new id.
            if (note == null && id != null) return null;
            if (note is { ReadOnly: true })
                throw new InvalidOperationException("That note was shared read-only, so it cannot be changed here.");
            if (note == null)
            {
                // A note arriving from a share keeps the mode and the origin its sender gave it; an edit never changes either.
                note = new Note { Id = Guid.NewGuid().ToString("N"), ReadOnly = input.ReadOnly, SharedFrom = input.SharedFrom,
                    SharedFromId = input.SharedFromId, SharedSourceId = input.SharedSourceId };
                _items.Add(note);
            }
            note.Title = input.Title ?? string.Empty;
            note.Body = input.Body ?? string.Empty;
            note.Pinned = input.Pinned;
            note.Images = input.Images ?? new();
            note.UpdatedUtc = DateTime.UtcNow;
            Save();
            return note;
        }
    }

    /// <summary>Moves the note to the trash. Returns false when there is no such note.</summary>
    public bool Delete(string id)
    {
        lock (_lock)
        {
            var note = _items.FirstOrDefault(n => n.Id == id);
            if (note == null) return false;
            if (note.ReadOnly)
                throw new InvalidOperationException("That note was shared read-only, so it cannot be deleted here.");
            var entry = TrashStore.Add("note", Label(note), note);
            var tombstone = new Smoke.Sync.Tombstone { Id = note.Id, Utc = DateTime.UtcNow };
            _deleted.Add(tombstone);
            try
            {
                _items.Remove(note);
                Save();
            }
            catch
            {
                _items.Add(note);
                _deleted.Remove(tombstone);
                TrashStore.Remove(entry.Id);
                throw;
            }
            return true;
        }
    }

    /// <summary>Puts a deleted note back. A note whose id is already present is not added twice. It is marked as edited now, so the restore reaches the other PCs over an earlier deletion.</summary>
    public void Restore(Note note)
    {
        lock (_lock)
        {
            if (_items.Any(n => n.Id == note.Id)) return;
            var tombstone = _deleted.FirstOrDefault(t => t.Id == note.Id);
            note.UpdatedUtc = DateTime.UtcNow;
            _items.Add(note);
            if (tombstone != null) _deleted.Remove(tombstone);
            try { Save(); }
            catch
            {
                _items.Remove(note);
                if (tombstone != null) _deleted.Add(tombstone);
                throw;
            }
        }
    }

    private static Note Clone(Note n) => new()
    {
        Id = n.Id,
        Title = n.Title ?? string.Empty,
        Body = n.Body ?? string.Empty,
        Pinned = n.Pinned,
        Images = n.Images ?? new(),
        ReadOnly = n.ReadOnly,
        SharedFrom = n.SharedFrom,
        SharedFromId = n.SharedFromId,
        SharedSourceId = n.SharedSourceId,
        UpdatedUtc = n.UpdatedUtc,
    };

    private static string Label(Note note)
    {
        var source = string.IsNullOrWhiteSpace(note.Title) ? note.Body : note.Title;
        var text = (source ?? string.Empty).Trim();
        if (text.Length == 0) return "(empty note)";
        return text.Length > 60 ? text[..60] + "..." : text;
    }

    // Each key is written exactly as its file was written: a compact JSON array.
    private void Save()
    {
        _kv.Put(ItemsKey, JsonSerializer.SerializeToElement(_items));
        _kv.Put(DeletedKey, JsonSerializer.SerializeToElement(_deleted));
    }
}
