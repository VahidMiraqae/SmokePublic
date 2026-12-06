using System.IO;
using System.Text.Json;

using Smoke.Data;

namespace Smoke.Notes;

public sealed class Note
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool Pinned { get; set; }
    /// <summary>Images as data URLs.</summary>
    public List<string> Images { get; set; } = new();
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>Keeps notes (text + images) in %LocalAppData%\Smoke\notes.json.</summary>
public sealed class NotesStore
{
    private static readonly string StorePath = Path.Combine(Smoke.Data.AppDir.Root, "notes.json");
    private static readonly string DeletedPath = Path.Combine(Smoke.Data.AppDir.Root, "notes-deleted.json");

    private readonly object _lock = new();
    private readonly List<Note> _items;
    private readonly List<Smoke.Sync.Tombstone> _deleted;

    public NotesStore()
    {
        _items = JsonFile.LoadOrDefault(StorePath, () => new List<Note>());
        _deleted = JsonFile.LoadOrDefault(DeletedPath, () => new List<Smoke.Sync.Tombstone>());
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

    public Note? Upsert(string? id, Note input)
    {
        lock (_lock)
        {
            var note = id == null ? null : _items.FirstOrDefault(n => n.Id == id);
            // An update for a missing id must not re-create the note under a new id.
            if (note == null && id != null) return null;
            if (note == null)
            {
                note = new Note { Id = Guid.NewGuid().ToString("N") };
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
        UpdatedUtc = n.UpdatedUtc,
    };

    private static string Label(Note note)
    {
        var source = string.IsNullOrWhiteSpace(note.Title) ? note.Body : note.Title;
        var text = (source ?? string.Empty).Trim();
        if (text.Length == 0) return "(empty note)";
        return text.Length > 60 ? text[..60] + "..." : text;
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        JsonFile.WriteAtomic(StorePath, JsonSerializer.Serialize(_items));
        JsonFile.WriteAtomic(DeletedPath, JsonSerializer.Serialize(_deleted));
    }
}
