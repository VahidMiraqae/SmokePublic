using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace AShort.Shortcuts;

/// <summary>A launcher button. Kind "open" opens a folder, file or http(s) link; "command" runs a program.</summary>
public sealed class Shortcut
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "open";
    public string Target { get; set; } = string.Empty;
    public string Args { get; set; } = string.Empty;
    public string Color { get; set; } = string.Empty;
}

/// <summary>
/// Stores the user's shortcuts and launches them. Only stored shortcuts can be run
/// (by id), so the API never executes a command supplied in a request.
/// </summary>
public sealed class ShortcutStore
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AShort", "shortcuts.json");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly List<Shortcut> _items;

    public ShortcutStore() => _items = Load();

    public IReadOnlyList<Shortcut> GetAll()
    {
        lock (_lock) return _items.Select(Clone).ToList();
    }

    public Shortcut Add(Shortcut input)
    {
        Validate(input);
        input.Id = Guid.NewGuid().ToString("N");
        lock (_lock)
        {
            _items.Add(input);
            Save();
        }
        return input;
    }

    public void Update(string id, Shortcut input)
    {
        Validate(input);
        lock (_lock)
        {
            var item = Find(id);
            item.Name = input.Name;
            item.Kind = input.Kind;
            item.Target = input.Target;
            item.Args = input.Args;
            item.Color = input.Color;
            Save();
        }
    }

    public void Remove(string id)
    {
        lock (_lock)
        {
            if (_items.RemoveAll(s => s.Id == id) > 0) Save();
        }
    }

    public void Run(string id)
    {
        Shortcut item;
        lock (_lock) item = Clone(Find(id));

        var psi = new ProcessStartInfo(item.Target) { UseShellExecute = true };
        if (item.Kind == "command")
        {
            psi.Arguments = item.Args;
            var dir = Path.GetDirectoryName(item.Target);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
        }
        Process.Start(psi)?.Dispose();
    }

    private static void Validate(Shortcut s)
    {
        s.Name = s.Name?.Trim() ?? string.Empty;
        s.Target = s.Target?.Trim().Trim('"') ?? string.Empty;
        s.Args ??= string.Empty;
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
        else if (!File.Exists(s.Target) && !Directory.Exists(s.Target) && s.Kind == "open")
        {
            throw new InvalidOperationException("Path not found.");
        }
    }

    private Shortcut Find(string id) =>
        _items.FirstOrDefault(s => s.Id == id) ?? throw new InvalidOperationException("Shortcut not found.");

    private static Shortcut Clone(Shortcut s) =>
        new() { Id = s.Id, Name = s.Name, Kind = s.Kind, Target = s.Target, Args = s.Args, Color = s.Color };

    private static List<Shortcut> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return new List<Shortcut>();
            return JsonSerializer.Deserialize<List<Shortcut>>(File.ReadAllText(StorePath)) ?? new List<Shortcut>();
        }
        catch
        {
            return new List<Shortcut>();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            var tmp = StorePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_items, Indented));
            File.Move(tmp, StorePath, overwrite: true);
        }
        catch
        {
            // Persistence is best effort.
        }
    }
}
