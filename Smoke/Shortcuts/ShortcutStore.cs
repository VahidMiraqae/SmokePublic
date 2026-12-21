using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.Storage;

namespace Smoke.Shortcuts;

/// <summary>A launcher button. Kind "open" opens a folder, file or http(s) link; "command" runs a program; "powershell" runs a PowerShell command (Target holds the script).</summary>
public sealed class Shortcut
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "open";
    public string Target { get; set; } = string.Empty;
    public string Args { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
    /// <summary>
    /// Question Smoke asks before running: the text typed into that dialog replaces <c>{input}</c> in the command
    /// and in the arguments. Empty means the shortcut runs as soon as it is clicked.
    /// </summary>
    public string Prompt { get; set; } = string.Empty;
    /// <summary>Folder the shortcut is grouped under on the page. Empty means no folder.</summary>
    public string Folder { get; set; } = string.Empty;
    /// <summary>
    /// True when another machine shared this shortcut as read-only: it can be launched here, but not changed or deleted.
    /// </summary>
    public bool ReadOnly { get; set; }
    /// <summary>
    /// The machine this shortcut came from, when another Smoke shared it: the name its owner gave that machine.
    /// Set once, when the share is agreed to, and never by an edit.
    /// </summary>
    public string SharedFrom { get; set; } = string.Empty;
    /// <summary>The member id of the machine that shared it, so a change here can be sent back to that machine.</summary>
    public string SharedFromId { get; set; } = string.Empty;
    /// <summary>The id of the shortcut on that machine, so its owner knows which of its own shortcuts a change is about.</summary>
    public string SharedSourceId { get; set; } = string.Empty;
    /// <summary>When the shortcut was last added, changed or restored. Used by the sync to decide between an edit and a deletion.</summary>
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>
/// Stores the user's shortcuts and launches them. Only stored shortcuts can be run
/// (by id), so the API never executes a command supplied in a request.
/// </summary>
/// <remarks>
/// The three documents (the shortcuts, their folders and their deletions) are stored items of the workspace:
/// <c>shortcuts</c>, <c>shortcuts.folders</c> and <c>shortcuts.deleted</c>. They used to be the loose files
/// <c>shortcuts.json</c>, <c>shortcut-folders.json</c> and <c>shortcuts-deleted.json</c> in the workspace root; those are
/// copied into the store once per instance (see <see cref="Smoke.Storage.KvStores.ImportRootFile"/>) and left where they
/// are as the rollback, never written again. Each key holds exactly what its file held - a bare JSON array - and not the
/// <c>{"Items":[..],"Deleted":[..]}</c> shape the sync uses. The sync section named "shortcuts" is built from the
/// in-memory copy (<see cref="Snapshot"/>), so its text, its hash and the file Smoke puts on GitHub are unchanged.
/// </remarks>
public sealed class ShortcutStore
{
    private const string ItemsKey = RootDocuments.ShortcutsKey;
    private const string FoldersKey = RootDocuments.ShortcutsFoldersKey;
    private const string DeletedKey = RootDocuments.ShortcutsDeletedKey;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly Smoke.Storage.IKvStore _kv;

    // Where the three documents used to sit as loose files, next to the store rather than inside its data folder.
    private readonly string _legacyRoot;

    private readonly object _lock = new();
    private readonly List<Shortcut> _items;
    private readonly List<string> _folders;
    private readonly List<Smoke.Sync.Tombstone> _deleted;

    public ShortcutStore() : this(Smoke.Data.KvStore.Shared, Smoke.Data.AppDir.Root) { }

    /// <summary>The store the documents live in, and the folder their old files sit in - separate so a test can use a temporary workspace.</summary>
    internal ShortcutStore(Smoke.Storage.IKvStore store, string legacyRoot)
    {
        _kv = store;
        _legacyRoot = legacyRoot;
        ImportOnce(); // once per instance, never on every read: a later read would replace a newer value with the old file
        _items = Load<Shortcut>(ItemsKey);
        _folders = Load<string>(FoldersKey);
        _deleted = Load<Smoke.Sync.Tombstone>(DeletedKey);
    }

    private void ImportOnce()
    {
        _kv.ImportRootFile(ItemsKey, Path.Combine(_legacyRoot, "shortcuts.json"));
        _kv.ImportRootFile(FoldersKey, Path.Combine(_legacyRoot, "shortcut-folders.json"));
        _kv.ImportRootFile(DeletedKey, Path.Combine(_legacyRoot, "shortcuts-deleted.json"));
    }

    /// <summary>Reads one key as the list its file used to hold. Nothing stored, or text that is not a list, gives an empty list.</summary>
    private List<T> Load<T>(string key)
    {
        var (value, _) = _kv.Get(key);
        if (value.ValueKind != JsonValueKind.Array) return new List<T>();
        return JsonSerializer.Deserialize<List<T>>(value.GetRawText()) ?? new List<T>();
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
            if (item.ReadOnly) throw new InvalidOperationException("That shortcut was shared read-only, so it cannot be changed here.");
            item.Name = input.Name;
            item.Kind = input.Kind;
            item.Target = input.Target;
            item.Args = input.Args;
            item.Color = input.Color;
            item.Folder = input.Folder;
            item.Prompt = input.Prompt;
            item.UpdatedUtc = DateTime.UtcNow;
        });
    }

    /// <summary>
    /// Sets the read-only flag of the shortcut this machine got when another Smoke shared the item
    /// <paramref name="sourceItemId"/> of its own. The sender can change its mind after the share was agreed, and that is
    /// share state, not an edit: the guard Update and Remove have is not in the way, and the shortcut is not marked as
    /// changed here - its UpdatedUtc is left alone, so a flip does not out-rank an edit in a merge; the next sync still
    /// carries the flag. Nothing is written when no
    /// copy of that id is here, and an empty id is refused rather than sweeping every shortcut this machine made.
    /// </summary>
    public void SetSharedMode(string sourceItemId, bool readOnly)
    {
        if (string.IsNullOrWhiteSpace(sourceItemId)) return;
        lock (_lock)
        {
            var shared = _items.Where(s => s.SharedSourceId == sourceItemId).ToList();
            foreach (var item in shared) item.ReadOnly = readOnly;
            if (shared.Count > 0) Save();
        }
    }

    /// <summary>Moves the shortcut to the trash.</summary>
    public void Remove(string id)
    {
        lock (_lock)
        {
            var item = _items.FirstOrDefault(s => s.Id == id);
            if (item == null) return;
            if (item.ReadOnly)
                throw new InvalidOperationException("That shortcut was shared read-only, so it cannot be deleted here.");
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
            // A read-only shortcut keeps the folder it names, so the folder cannot be taken out from under it. The pin is
            // about the copy as it stands, not about the share it came from: a copy the sender made editable is not pinned.
            if (_items.Any(s => s.Folder == name && s.ReadOnly))
                throw new InvalidOperationException("That folder holds a shortcut another machine shared read-only, so it stays.");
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

    /// <summary>
    /// Launches a shortcut. <paramref name="input"/> is the text typed into the shortcut's prompt, or null when it
    /// has none; it replaces every <c>{input}</c> in the command.
    /// </summary>
    public void Run(string id, string? input = null)
    {
        Shortcut item;
        lock (_lock) item = Clone(Find(id));

        // A shortcut that arrived from another machine was never checked against this PC, so the target is checked
        // here rather than trusted: running is the moment an unchecked path matters.
        Validate(item);

        Process.Start(Build(item, input ?? string.Empty))?.Dispose();
    }

    /// <summary>
    /// What <see cref="Run"/> launches, with the typed value put where <c>{input}</c> sits. Built apart from the
    /// launch so a test can check the command without starting anything.
    /// </summary>
    /// <remarks>
    /// PowerShell gets the text exactly as typed, because the command was written by hand and quoting it would put
    /// quotes inside the strings it already has. A program gets it quoted, so a value holding a space stays one argument.
    /// </remarks>
    internal static ProcessStartInfo Build(Shortcut item, string input)
    {
        if (item.Kind == "powershell")
        {
            // Runs hidden; Smoke passes its own elevation on, so admin cmdlets work when Smoke is elevated.
            var shell = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
            shell.ArgumentList.Add("-NoProfile");
            shell.ArgumentList.Add("-ExecutionPolicy");
            shell.ArgumentList.Add("Bypass");
            shell.ArgumentList.Add("-Command");
            shell.ArgumentList.Add(Fill(item, input));
            return shell;
        }

        var psi = new ProcessStartInfo(item.Target) { UseShellExecute = true };
        if (item.Kind == "command")
        {
            psi.Arguments = Fill(item, input);
            var dir = Path.GetDirectoryName(item.Target);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
        }
        return psi;
    }

    /// <summary>
    /// Puts the typed value into the command at every <c>{input}</c>. A shortcut with no prompt is left exactly as it
    /// was written, so the shortcuts saved before this existed keep running. A shortcut that does ask but never uses
    /// the answer would look as if it did nothing, so that is refused rather than run.
    /// </summary>
    private static string Fill(Shortcut item, string input)
    {
        var powershell = item.Kind == "powershell";
        var template = powershell ? item.Target : item.Args;
        if (item.Prompt.Length == 0) return template;
        if (!template.Contains("{input}", StringComparison.Ordinal))
            throw new InvalidOperationException("The command does not use {input}, so there is nowhere to put the value you were asked for.");
        // PowerShell gets the text as typed: the command was written by hand, and quoting it would put quotes
        // inside the strings it already has. A program gets it quoted, so a value holding a space stays one argument.
        if (powershell) return template.Replace("{input}", input, StringComparison.Ordinal);
        // A template that already wraps the value in quotes gets the quoted value in place of the whole thing,
        // so -Name "{input}" does not come out wearing two sets of quotes.
        return template
            .Replace("\"{input}\"", Quote(input), StringComparison.Ordinal)
            .Replace("{input}", Quote(input), StringComparison.Ordinal);
    }

    /// <summary>
    /// Quotes a value for a program's arguments. The backslash rules are the Windows parser's: a quote is literal only
    /// when an odd number of backslashes precedes it, so the runs before an interior quote are doubled and one added,
    /// and the run before the closing quote is doubled - otherwise a path ending in a backslash swallows the rest.
    /// </summary>
    private static string Quote(string value)
    {
        var backslash = '\\';
        var quote = '"';
        var text = new System.Text.StringBuilder().Append(quote);
        var slashes = 0;
        foreach (var c in value)
        {
            if (c == backslash) { slashes++; continue; }
            if (c == quote) { text.Append(backslash, slashes * 2 + 1).Append(quote); slashes = 0; continue; }
            text.Append(backslash, slashes).Append(c);
            slashes = 0;
        }
        return text.Append(backslash, slashes * 2).Append(quote).ToString();
    }

    private static void Validate(Shortcut s, bool checkTargetExists = true)
    {
        s.Name = s.Name?.Trim() ?? string.Empty;
        s.Target = s.Target?.Trim() ?? string.Empty;
        // A program name may be pasted wrapped in quotes; a PowerShell script may legitimately end in one.
        if (s.Kind != "powershell") s.Target = s.Target.Trim('"');
        s.Args ??= string.Empty;
        s.Folder = s.Folder?.Trim() ?? string.Empty;
        s.Prompt = s.Prompt?.Trim() ?? string.Empty;
        // Only a shortcut that runs something can use an answer: "open" has nowhere to put it.
        if (s.Kind != "command" && s.Kind != "powershell") s.Prompt = string.Empty;
        if (s.Name.Length == 0) throw new InvalidOperationException("Name is required.");
        if (s.Target.Length == 0) throw new InvalidOperationException("Target is required.");
        if (s.Kind != "open" && s.Kind != "command" && s.Kind != "powershell") throw new InvalidOperationException("Unknown kind.");

        var isUrl = s.Target.Contains("://", StringComparison.Ordinal);
        if (isUrl)
        {
            if (s.Kind != "open" ||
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
        new() { Id = s.Id, Name = s.Name, Kind = s.Kind, Target = s.Target, Args = s.Args, Color = s.Color, Folder = s.Folder, Prompt = s.Prompt, ReadOnly = s.ReadOnly, SharedFrom = s.SharedFrom,
            SharedFromId = s.SharedFromId, SharedSourceId = s.SharedSourceId, UpdatedUtc = s.UpdatedUtc };

    // Applies a change and saves it. If the save fails, the list goes back to its previous state, so memory never disagrees with the store.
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

    // Each key is written exactly as its file was written: an indented JSON array.
    private void Save()
    {
        _kv.Put(ItemsKey, JsonSerializer.SerializeToElement(_items, Indented));
        _kv.Put(DeletedKey, JsonSerializer.SerializeToElement(_deleted, Indented));
    }

    private void SaveFolders() => _kv.Put(FoldersKey, JsonSerializer.SerializeToElement(_folders, Indented));

    private List<string> AllFolders() =>
        _folders.Concat(_items.Select(s => s.Folder))
            .Where(f => f.Length > 0).Distinct().OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
}
