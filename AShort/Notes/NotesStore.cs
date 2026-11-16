using System.IO;
using System.Text.Json;

namespace AShort.Notes;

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
        try
        {
            _items = File.Exists(StorePath)
                ? JsonSerializer.Deserialize<List<Note>>(File.ReadAllText(StorePath)) ?? new()
                : new();
        }
        catch { _items = new(); }
    }

    public IReadOnlyList<Note> GetAll()
    {
        lock (_lock)
            return _items.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.UpdatedUtc).ToList();
    }

    public Note Upsert(string? id, Note input)
    {
        lock (_lock)
        {
            var note = id == null ? null : _items.FirstOrDefault(n => n.Id == id);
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

    public void Delete(string id)
    {
        lock (_lock)
        {
            _items.RemoveAll(n => n.Id == id);
            Save();
        }
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(_items));
    }
}
