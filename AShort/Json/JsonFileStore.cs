using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AShort.Json;

/// <summary>
/// Remembers the JSON files the user opened in the viewer and reads/writes them.
/// Only remembered files can be read or written, so the API cannot be used to
/// touch arbitrary paths.
/// </summary>
public sealed class JsonFileStore
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AShort", "json-links.json");

    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly List<string> _links;

    private static readonly string PinsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AShort", "json-pins.json");

    // Form pins per file, kept as opaque JSON: [{ path: [..], name?, rule?, asText? }].
    private readonly Dictionary<string, JsonNode> _pins;

    public JsonFileStore()
    {
        _links = Load();
        _pins = LoadPins();
    }

    public JsonNode GetPins(string path)
    {
        var full = RequireLink(path);
        lock (_lock)
            return _pins.TryGetValue(full, out var pins) ? pins.DeepClone() : new JsonArray();
    }

    public void SetPins(string path, JsonNode pins)
    {
        var full = RequireLink(path);
        if (pins is not JsonArray) throw new InvalidOperationException("Pins must be a list.");
        lock (_lock)
        {
            _pins[full] = pins.DeepClone();
            SavePins();
        }
    }

    private static Dictionary<string, JsonNode> LoadPins()
    {
        try
        {
            if (File.Exists(PinsPath) &&
                JsonNode.Parse(File.ReadAllText(PinsPath)) is JsonObject obj)
                return obj.Where(kv => kv.Value is not null)
                    .ToDictionary(kv => kv.Key, kv => kv.Value!.DeepClone(), StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            // Fall through to an empty set.
        }
        return new Dictionary<string, JsonNode>(StringComparer.OrdinalIgnoreCase);
    }

    private void SavePins()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PinsPath)!);
            var obj = new JsonObject();
            foreach (var (k, v) in _pins) obj[k] = v.DeepClone();
            var tmp = PinsPath + ".tmp";
            File.WriteAllText(tmp, obj.ToJsonString(Indented));
            File.Move(tmp, PinsPath, overwrite: true);
        }
        catch
        {
            // Persistence is best effort.
        }
    }

    public IReadOnlyList<string> GetLinks()
    {
        lock (_lock) return _links.ToList();
    }

    public void AddLink(string path)
    {
        var full = Normalize(path);
        if (!File.Exists(full)) throw new FileNotFoundException("File not found.", full);
        if (!full.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only .json files can be opened.");

        lock (_lock)
        {
            if (_links.Any(l => l.Equals(full, StringComparison.OrdinalIgnoreCase))) return;
            _links.Add(full);
            Save();
        }
    }

    public void RemoveLink(string path)
    {
        var full = Normalize(path);
        lock (_lock)
        {
            if (_links.RemoveAll(l => l.Equals(full, StringComparison.OrdinalIgnoreCase)) > 0) Save();
        }
    }

    /// <summary>Reads a remembered file; comments and trailing commas are accepted and dropped.</summary>
    public string Read(string path)
    {
        var full = RequireLink(path);
        var node = JsonNode.Parse(File.ReadAllText(full), documentOptions: Lenient);
        return node?.ToJsonString(Indented) ?? "null";
    }

    /// <summary>Validates and writes new content for a remembered file (indented).</summary>
    public void Write(string path, string content)
    {
        var full = RequireLink(path);
        var node = JsonNode.Parse(content, documentOptions: Lenient);
        var text = node?.ToJsonString(Indented) ?? "null";
        var tmp = full + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, full, overwrite: true);
    }

    private string RequireLink(string path)
    {
        var full = Normalize(path);
        lock (_lock)
        {
            if (!_links.Any(l => l.Equals(full, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("File is not in the opened list.");
        }
        return full;
    }

    private static string Normalize(string path) => Path.GetFullPath(path.Trim().Trim('"'));

    private static List<string> Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return new List<string>();
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(StorePath)) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(_links, Indented));
        }
        catch
        {
            // Persistence is best effort.
        }
    }
}
