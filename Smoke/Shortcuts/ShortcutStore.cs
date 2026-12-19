using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.Shortcuts;

/// <summary>A launcher button. Kind "open" opens a folder, file or http(s) link; "command" runs a program.</summary>
public sealed class Shortcut
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "open";
    public string Target { get; set; } = string.Empty;
    public string Args { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    /// <summary>Folder the shortcut is grouped under on the page. Empty means no folder.</summary>
    public string Folder { get; set; } = string.Empty;
    /// <summary>When the shortcut was last added, changed or restored. Used by the sync to decide between an edit and a deletion.</summary>
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>
/// Stores the user's shortcuts and launches them. Only stored shortcuts can be run
/// (by id), so the API never executes a command supplied in a request.
/// </summary>
public sealed class ShortcutStore
{
    private static readonly string StorePath = Path.Combine(Smoke.Data.AppDir.Root, "shortcuts.json");

    private static readonly string FoldersPath = Path.Combine(
        Path.GetDirectoryName(StorePath)!, "shortcut-folders.json");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private static readonly string DeletedPath = Path.Combine(Path.GetDirectoryName(StorePath)!, "shortcuts-deleted.json");

    private readonly object _lock = new();
    private readonly List<Shortcut> _items;
    private readonly List<string> _folders;
    private readonly List<Smoke.Sync.Tombstone> _deleted;

    public ShortcutStore()
    {
        _items = Load();
        _folders = JsonFile.LoadOrDefault(FoldersPath, () => new List<string>());
        _deleted = JsonFile.LoadOrDefault(DeletedPath, () => new List<Smoke.Sync.Tombstone>());
    }

    public IReadOnlyList<Shortcut> GetAll()
    {
        lock (_lock) return _items.Select(Clone).ToList();
    }

    /// <summary>The shortcuts and the deletions made, for the sync.</summary>
    public Smoke.Sync.Snapshot<Shortcut> Snapshot()
    {
        lock (_lock) return Current();
    }

    private Smoke.Sync.Snapshot<Shortcut> Current() => new()
    {
        Items = _items.Select(Clone).ToList(),
        Deleted = _deleted.Select(t => new Smoke.Sync.Tombstone { Id = t.Id, Utc = t.Utc }).ToList(),
    };

    /// <summary>
    /// Replaces the shortcuts and deletions with the merged copy from the sync, but only if they still read as
    /// <paramref name="expected"/> (the text the merge was based on). Returns the stored text.
    /// </summary>
    public string ReplaceFromSync(Smoke.Sync.Snapshot<Shortcut> snapshot, string expected)
    {
        lock (_lock)
        {
            if (JsonSerializer.Serialize(Current()) != expected)
                throw new Smoke.Sync.SyncRetryException("The shortcuts changed while syncing. Smoke tries again on the next sync.");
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

    public Shortcut Add(Shortcut input) => AddInternal(input, checkTargetExists: true);

    /// <summary>
    /// Adds a shortcut shared by another Smoke. Its target is normally on the other PC only, so the path
    /// check Add does is skipped; the Run button reports a missing target instead.
    /// </summary>
    public Shortcut AddShared(Shortcut input) => AddInternal(input, checkTargetExists: false);

    private Shortcut AddInternal(Shortcut input, bool checkTargetExists)
    {
        Validate(input, checkTargetExists);
        input.Id = Guid.NewGuid().ToString("N");
        input.UpdatedUtc = DateTime.UtcNow;
        Change(() => _items.Add(input));
        return input;
    }

    public void Update(string id, Shortcut input)
    {
        Validate(input);
        Change(() =>
        {
            var item = Find(id);
            item.Name = input.Name;
            item.Kind = input.Kind;
            item.Target = input.Target;
            item.Args = input.Args;
            item.Color = input.Color;
            item.Folder = input.Folder;
            item.UpdatedUtc = DateTime.UtcNow;
        });
    }

    /// <summary>Moves the shortcut to the trash.</summary>
    public void Remove(string id)
    {
        lock (_lock)
        {
            var item = _items.FirstOrDefault(s => s.Id == id);
            if (item == null) return;
            var entry = TrashStore.Add("shortcut", item.Name, Clone(item));
            var tombstone = new Smoke.Sync.Tombstone { Id = item.Id, Utc = DateTime.UtcNow };
            _deleted.Add(tombstone);
            try { Change(() => _items.Remove(item)); }
            catch { _deleted.Remove(tombstone); TrashStore.Remove(entry.Id); throw; }
        }
    }

    /// <summary>Puts a deleted shortcut back. A shortcut whose id is already present is not added twice. It is marked as edited now, so the restore reaches the other PCs over an earlier deletion.</summary>
    public void Restore(Shortcut item)
    {
        lock (_lock)
        {
            if (_items.Any(s => s.Id == item.Id)) return;
            var tombstone = _deleted.FirstOrDefault(t => t.Id == item.Id);
            item.UpdatedUtc = DateTime.UtcNow;
            if (tombstone != null) _deleted.Remove(tombstone);
            try { Change(() => _items.Add(item)); }
            catch { if (tombstone != null) _deleted.Add(tombstone); throw; }
        }
    }

    /// <summary>Every folder: the ones created on their own, plus any that shortcuts are in.</summary>
    public IReadOnlyList<string> GetFolders()
    {
        lock (_lock) return AllFolders();
    }

    /// <summary>Creates an empty folder. Does nothing if the folder already exists.</summary>
    public void AddFolder(string name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0) throw new InvalidOperationException("Folder name is required.");
        lock (_lock)
        {
            if (AllFolders().Contains(name)) return;
            var before = new List<string>(_folders);
            _folders.Add(name);
            try { SaveFolders(); }
            catch { _folders.Clear(); _folders.AddRange(before); throw; }
        }
    }

    /// <summary>Deletes a folder. Its shortcuts are kept and move out to the top level.</summary>
    public void RemoveFolder(string name)
    {
        lock (_lock)
        {
            var beforeFolders = new List<string>(_folders);
            var beforeItems = _items.Select(Clone).ToList();
            _folders.RemoveAll(f => f == name);
            foreach (var s in _items.Where(s => s.Folder == name)) s.Folder = string.Empty;
            try { SaveFolders(); Save(); }
            catch
            {
                _folders.Clear(); _folders.AddRange(beforeFolders);
                _items.Clear(); _items.AddRange(beforeItems);
                throw;
            }
        }
    }

    public void Run(string id)
    {
        Shortcut item;
        lock (_lock) item = Clone(Find(id));

        // A shortcut that arrived from another machine was never checked against this PC, so the target is checked
        // here rather than trusted: running is the moment an unchecked path matters.
        Validate(item);

        var psi = new ProcessStartInfo(item.Target) { UseShellExecute = true };
        if (item.Kind == "command")
        {
            psi.Arguments = item.Args;
            var dir = Path.GetDirectoryName(item.Target);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
        }
        Process.Start(psi)?.Dispose();
    }

    private static void Validate(Shortcut s, bool checkTargetExists = true)
    {
        s.Name = s.Name?.Trim() ?? string.Empty;
        s.Target = s.Target?.Trim().Trim('"') ?? string.Empty;
        s.Args ??= string.Empty;
        s.Folder = s.Folder?.Trim() ?? string.Empty;
        if (s.Name.Length == 0) throw new InvalidOperationException("Name is required.");
        if (s.Target.Length == 0) throw new InvalidOperationException("Target is required.");
        if (s.Kind != "open" && s.Kind != "command") throw new InvalidOperationException("Unknown kind.");

        var isUrl = s.Target.Contains("://", StringComparison.Ordinal);
        if (isUrl)
        {
            if (s.Kind == "command" ||
                !Uri.TryCreate(s.Target, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("Links must be http or https.");
        }
        else if (checkTargetExists && !File.Exists(s.Target) && !Directory.Exists(s.Target) && s.Kind == "open")
        {
            throw new InvalidOperationException("Path not found.");
        }
    }

    private Shortcut Find(string id) =>
        _items.FirstOrDefault(s => s.Id == id) ?? throw new InvalidOperationException("Shortcut not found.");

    private static Shortcut Clone(Shortcut s) =>
        new() { Id = s.Id, Name = s.Name, Kind = s.Kind, Target = s.Target, Args = s.Args, Color = s.Color, Folder = s.Folder, UpdatedUtc = s.UpdatedUtc };

    private static List<Shortcut> Load()
    {
        // An unreadable file is set aside by LoadOrDefault, so the next save cannot overwrite it.
        return JsonFile.LoadOrDefault(StorePath, () => new List<Shortcut>());
    }

    // Applies a change and saves it. If the save fails, the list goes back to its previous state, so memory never disagrees with the file.
    private void Change(Action apply)
    {
        lock (_lock)
        {
            var before = _items.Select(Clone).ToList();
            apply();
            try
            {
                Save();
            }
            catch
            {
                _items.Clear();
                _items.AddRange(before);
                throw;
            }
        }
    }

    private void Save()
    {
        JsonFile.WriteAtomic(StorePath, JsonSerializer.Serialize(_items, Indented));
        JsonFile.WriteAtomic(DeletedPath, JsonSerializer.Serialize(_deleted, Indented));
    }

    private void SaveFolders() => JsonFile.WriteAtomic(FoldersPath, JsonSerializer.Serialize(_folders, Indented));

    private List<string> AllFolders() =>
        _folders.Concat(_items.Select(s => s.Folder))
            .Where(f => f.Length > 0).Distinct().OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
}
