using System.IO;
using System.Text.Json;
using Smoke.Notes;
using Smoke.Shortcuts;

namespace Smoke.ShareIt;

/// <summary>One thing the ShareIt page can offer to another Smoke.</summary>
public sealed record ShareItem(string Id, string Title, string Detail);

/// <summary>
/// The copy of an item that travels to the other PC: Json for a module row, FileName and FileBytes for a file.
/// </summary>
public sealed record ShareCapture(string Title, string Detail, string? Json, string? FileName, byte[]? FileBytes);

/// <summary>
/// One Smoke module the ShareIt page takes data from. Items and Capture run on the machine that shares;
/// Apply runs on the other machine, after its user has agreed, and adds the copy to this PC.
/// </summary>
public interface IShareModule
{
    string Id { get; }

    /// <summary>Name the page shows for this module.</summary>
    string Title { get; }

    /// <summary>True when the user types a file path instead of picking a row from the list.</summary>
    bool TakesPath { get; }

    /// <summary>What can be shared from this module right now.</summary>
    IReadOnlyList<ShareItem> Items();

    /// <summary>The copy to send. Throws InvalidOperationException when the item is gone or too large to send.</summary>
    ShareCapture Capture(string itemId);

    /// <summary>
    /// Adds the copy to this PC and returns the name of the row it created, so the page can link to it.
    /// Never runs anything it received: it only writes to the module's own store.
    /// </summary>
    string Apply(ReceivedShare share);

    /// <summary>
    /// Puts captured data over an item this machine already holds, keeping its id. Used when an owner agrees to a
    /// change another machine proposed, and when a proposed change is refused and the copy goes back to what it was.
    /// Throws InvalidOperationException when the item is gone or the data is not one this module wrote.
    /// </summary>
    string Restore(string itemId, string json);

    /// <summary>
    /// The id of the item on the machine that shared it, empty when this item is this machine's own. A change made
    /// to a copy names that id back, so the owner knows which of its own items the change is about.
    /// </summary>
    string SharedSourceId(string itemId);

    /// <summary>
    /// Sets what this machine may do with the copy of one of its items another machine shared, named by its id on that
    /// machine. The sender can change its mind after the copy arrived, so this writes the flag directly: the read-only
    /// guards in the stores are there to stop an edit, not to stop a change of share state.
    /// </summary>
    void SetSharedMode(string sourceItemId, bool readOnly);
}

/// <summary>How a shared copy is written as JSON, and how it is read back.</summary>
internal static class ShareJson
{
    public static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Null when the text is not the JSON this module wrote, so a bad offer is refused.</summary>
    public static T? Read<T>(string json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<T>(json, Options); }
        catch (JsonException) { return null; }
    }
}

/// <summary>Notes: the title, text and images of one note.</summary>
public sealed class NotesShareModule : IShareModule
{
    /// <summary>A note and its images have to fit in one peer message.</summary>
    public const int MaxJsonCharacters = 2_000_000;

    private readonly NotesStore _notes;

    public NotesShareModule(NotesStore notes) => _notes = notes;

    public string Id => "notes";
    public string Title => "Notes";
    public bool TakesPath => false;

    public IReadOnlyList<ShareItem> Items() => _notes.GetAll()
        .Select(n => new ShareItem(n.Id, Label(n), Detail(n)))
        .ToList();

    public ShareCapture Capture(string itemId)
    {
        var note = _notes.Find(itemId) ?? throw new InvalidOperationException("That note is gone.");
        var json = JsonSerializer.Serialize(new SharedNote
        {
            Title = note.Title ?? string.Empty,
            Body = note.Body ?? string.Empty,
            Pinned = note.Pinned,
            Images = note.Images ?? new(),
        }, ShareJson.Options);
        if (json.Length > MaxJsonCharacters)
            throw new InvalidOperationException("That note is too large to share. Remove some images and try again.");
        return new ShareCapture(Label(note), Detail(note), json, null, null);
    }

    public string Apply(ReceivedShare share)
    {
        var copy = ShareJson.Read<SharedNote>(share.Data) ?? throw new InvalidOperationException("The shared note could not be read.");
        var note = _notes.Upsert(null, new Note
        {
            Title = copy.Title,
            Body = copy.Body,
            Pinned = copy.Pinned,
            Images = copy.Images,
            // The sender chose what this PC may do with the copy: read-only keeps it as it arrived.
            ReadOnly = share.Mode == ShareMode.ReadOnly,
            // And where it came from, so the row can say whose it was and a change can be sent back.
            SharedFrom = share.PeerName,
            SharedFromId = share.PeerId,
            SharedSourceId = share.ItemId,
        }) ?? throw new InvalidOperationException("The note could not be added.");
        return Label(note);
    }

    /// <summary>Puts captured note data over the note this machine already holds, keeping its id.</summary>
    public string Restore(string itemId, string json)
    {
        var copy = ShareJson.Read<SharedNote>(json) ?? throw new InvalidOperationException("The shared note could not be read.");
        var note = _notes.Upsert(itemId, new Note
        {
            Title = copy.Title,
            Body = copy.Body,
            Pinned = copy.Pinned,
            Images = copy.Images,
        }) ?? throw new InvalidOperationException("The note could not be updated.");
        return Label(note);
    }

    public string SharedSourceId(string itemId) => _notes.Find(itemId)?.SharedSourceId ?? string.Empty;

    /// <summary>Read-only or not, for the copy of a note the sender shared under that id. Nothing happens when it is gone.</summary>
    public void SetSharedMode(string sourceItemId, bool readOnly) => _notes.SetSharedMode(sourceItemId, readOnly);

    internal static string Label(Note note)
    {
        var source = string.IsNullOrWhiteSpace(note.Title) ? note.Body : note.Title;
        var text = (source ?? string.Empty).Trim();
        if (text.Length == 0) return "(empty note)";
        return text.Length > 80 ? text[..80] + "..." : text;
    }

    private static string Detail(Note note) =>
        note.Images.Count == 0 ? "note" : $"{note.Images.Count} image{(note.Images.Count == 1 ? "" : "s")}";

    /// <summary>What goes over the wire for one note. Images stay data URLs, as the notes page keeps them.</summary>
    internal sealed class SharedNote
    {
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public bool Pinned { get; set; }
        public List<string> Images { get; set; } = new();
    }
}

/// <summary>Shortcuts: a launcher button, including the folder it sits in.</summary>
public sealed class ShortcutsShareModule : IShareModule
{
    private readonly ShortcutStore _shortcuts;

    public ShortcutsShareModule(ShortcutStore shortcuts) => _shortcuts = shortcuts;

    public string Id => "shortcuts";
    public string Title => "Shortcuts";
    public bool TakesPath => false;

    public IReadOnlyList<ShareItem> Items() => _shortcuts.GetAll()
        .Select(s => new ShareItem(s.Id, s.Name, s.Folder.Length == 0 ? s.Kind : $"{s.Kind} in {s.Folder}"))
        .ToList();

    public ShareCapture Capture(string itemId)
    {
        var shortcut = _shortcuts.GetAll().FirstOrDefault(s => s.Id == itemId)
            ?? throw new InvalidOperationException("That shortcut is gone.");
        var json = JsonSerializer.Serialize(new SharedShortcut
        {
            Name = shortcut.Name,
            Kind = shortcut.Kind,
            Target = shortcut.Target,
            Args = shortcut.Args,
            Color = shortcut.Color,
            Folder = shortcut.Folder,
            Prompt = shortcut.Prompt,
        }, ShareJson.Options);
        return new ShareCapture(shortcut.Name, shortcut.Target, json, null, null);
    }

    public string Apply(ReceivedShare share)
    {
        var copy = ShareJson.Read<SharedShortcut>(share.Data) ?? throw new InvalidOperationException("The shared shortcut could not be read.");
        // The target usually does not exist on the other PC, so it is added without the path check the page's own Add does.
        var added = _shortcuts.AddShared(new Smoke.Shortcuts.Shortcut
        {
            Name = copy.Name,
            Kind = copy.Kind,
            Target = copy.Target,
            Args = copy.Args,
            Color = copy.Color,
            Folder = copy.Folder,
            Prompt = copy.Prompt,
            ReadOnly = share.Mode == ShareMode.ReadOnly,
            // Where it came from, so the row can say whose it was and a change can be sent back.
            SharedFrom = share.PeerName,
            SharedFromId = share.PeerId,
            SharedSourceId = share.ItemId,
        });
        return added.Name;
    }

    /// <summary>Puts captured shortcut data over the shortcut this machine already holds, keeping its id.</summary>
    public string Restore(string itemId, string json)
    {
        var copy = ShareJson.Read<SharedShortcut>(json) ?? throw new InvalidOperationException("The shared shortcut could not be read.");
        _shortcuts.Update(itemId, new Smoke.Shortcuts.Shortcut
        {
            Name = copy.Name,
            Kind = copy.Kind,
            Target = copy.Target,
            Args = copy.Args,
            Color = copy.Color,
            Folder = copy.Folder,
            Prompt = copy.Prompt,
        });
        return copy.Name;
    }

    public string SharedSourceId(string itemId) => _shortcuts.GetAll().FirstOrDefault(s => s.Id == itemId)?.SharedSourceId ?? string.Empty;

    /// <summary>Read-only or not, for the copy of a shortcut the sender shared under that id. Nothing happens when it is gone.</summary>
    public void SetSharedMode(string sourceItemId, bool readOnly) => _shortcuts.SetSharedMode(sourceItemId, readOnly);

    /// <summary>What goes over the wire for one shortcut. The id is left out: the other PC makes its own.</summary>
    internal sealed class SharedShortcut
    {
        public string Name { get; set; } = string.Empty;
        public string Kind { get; set; } = "open";
        public string Target { get; set; } = string.Empty;
        public string Args { get; set; } = string.Empty;
        public string Color { get; set; } = string.Empty;
        public string Folder { get; set; } = string.Empty;
        /// <summary>The question the other PC asks before running, so a shared script shortcut asks the same thing here.</summary>
        public string Prompt { get; set; } = string.Empty;
    }
}

/// <summary>
/// Installers: a setup file (.msi, .msp or .exe) from this machine, and the ones this PC already agreed to, so a
/// file can be handed on to a third machine. Agreeing only keeps the file; the Install button is what runs it.
/// </summary>
public sealed class InstallerShareModule : IShareModule
{
    /// <summary>Keeps one offer inside the size a peer message can carry.</summary>
    public const long MaxFileBytes = 10L * 1024 * 1024;

    private static readonly string[] AllowedExtensions = { ".msi", ".msp", ".exe" };

    private readonly ShareItStore _store;

    public InstallerShareModule(ShareItStore store) => _store = store;

    public string Id => "installers";
    public string Title => "Installers";
    public bool TakesPath => true;

    /// <summary>The installer files this PC agreed to keep, by the name they were sent with.</summary>
    public IReadOnlyList<ShareItem> Items()
    {
        if (!Directory.Exists(_store.InstallersFolder)) return Array.Empty<ShareItem>();
        var items = new List<ShareItem>();
        foreach (var folder in Directory.GetDirectories(_store.InstallersFolder))
        {
            foreach (var file in Directory.GetFiles(folder).Where(IsAllowed))
            {
                var info = new FileInfo(file);
                items.Add(new ShareItem(file, info.Name, Size(info.Length)));
            }
        }
        return items;
    }

    public ShareCapture Capture(string itemId)
    {
        var path = (itemId ?? string.Empty).Trim().Trim('"');
        if (path.Length == 0) throw new InvalidOperationException("Give the file you want to share.");
        if (!File.Exists(path)) throw new InvalidOperationException("That file is not on this PC.");
        if (!IsAllowed(path)) throw new InvalidOperationException("Only .msi, .msp and .exe files can be shared.");
        var info = new FileInfo(path);
        if (info.Length == 0) throw new InvalidOperationException("That file is empty.");
        if (info.Length > MaxFileBytes)
            throw new InvalidOperationException($"The file is larger than {MaxFileBytes / (1024 * 1024)} MB.");
        return new ShareCapture(info.Name, Size(info.Length), null, info.Name, File.ReadAllBytes(path));
    }

    /// <summary>Moves the file out of the pending folder into the installers folder, where the Install button can reach it.</summary>
    public string Apply(ReceivedShare share)
    {
        if (share.FileName is null) throw new InvalidOperationException("That share has no file.");
        var name = Path.GetFileName(share.FileName);
        if (name.Length == 0 || !IsAllowed(name)) throw new InvalidOperationException("The shared file is not an installer.");
        var from = Path.Combine(_store.PendingFolderFor(share.Id), name);
        if (!File.Exists(from)) throw new InvalidOperationException("The shared file is no longer on this PC.");

        var to = _store.InstallerPathFor(share);
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, overwrite: true);
        return name;
    }

    /// <summary>A file has no edit to confirm: a copy of it is either the file that was sent or a different one.</summary>
    public string Restore(string itemId, string json) =>
        throw new InvalidOperationException("A shared file cannot be changed, so there is nothing to confirm.");

    /// <summary>A file is not an item of a store, so it has no id on the machine that shared it.</summary>
    public string SharedSourceId(string itemId) => string.Empty;

    /// <summary>A file has no read-only state: agreeing to a share only keeps the file, so there is nothing to set.</summary>
    public void SetSharedMode(string sourceItemId, bool readOnly) { }

    public static bool IsAllowed(string path) =>
        AllowedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static string Size(long bytes) => $"{bytes / 1024} KB";
}

/// <summary>
/// The modules the ShareIt page can take data from. Sharing another Smoke module means adding it here, so the page
/// and the peer message handling stay the same for every module.
/// </summary>
public sealed class ShareModuleRegistry
{
    private readonly Dictionary<string, IShareModule> _modules;

    public ShareModuleRegistry(IEnumerable<IShareModule> modules)
    {
        _modules = new Dictionary<string, IShareModule>(StringComparer.OrdinalIgnoreCase);
        foreach (var module in modules) _modules[module.Id] = module;
    }

    public IReadOnlyList<IShareModule> All() => _modules.Values.ToList();

    /// <summary>Throws when no module has that id, so a bad request is answered with the list of valid ones.</summary>
    public IShareModule Find(string moduleId) =>
        _modules.TryGetValue(moduleId ?? string.Empty, out var module)
            ? module
            : throw new InvalidOperationException($"Unknown module. Use one of: {string.Join(", ", _modules.Keys)}.");

    /// <summary>Null when the module is unknown, which is how an offer for a module this Smoke does not have is refused.</summary>
    public IShareModule? FindOrNull(string moduleId) =>
        _modules.TryGetValue(moduleId ?? string.Empty, out var module) ? module : null;
}
