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

/// <summary>Keeps notes (text + images) in %LocalAppData%\AShort\notes.json.</summary>
public sealed class NotesStore
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AShort", "notes.json");

    private readonly object _lock = new();
    private readonly List<Note> _items;

    public NotesStore()
    {
        _items = JsonFile.LoadOrDefault(StorePath, () => new List<Note>());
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
            try
            {
                _items.Remove(note);
                Save();
            }
            catch
            {
                _items.Add(note);
                TrashStore.Remove(entry.Id);
                throw;
            }
            return true;
        }
    }

    /// <summary>Puts a deleted note back. A note whose id is already present is not added twice.</summary>
    public void Restore(Note note)
    {
        lock (_lock)
        {
            if (_items.Any(n => n.Id == note.Id)) return;
            _items.Add(note);
            try { Save(); }
            catch { _items.Remove(note); throw; }
        }
    }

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
    }
}
