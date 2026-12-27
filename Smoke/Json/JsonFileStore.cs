using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Smoke.Data;
using Smoke.Storage;

namespace Smoke.Json;

/// <summary>
/// Remembers the JSON files the user opened in the viewer and reads/writes them.
/// Only remembered files can be read or written, so the API cannot be used to
/// touch arbitrary paths.
/// </summary>
/// <remarks>
/// The two documents - the opened files and the form pins - are stored items like every other one, so they travel with
/// the workspace backup and carry a version tag. They used to be <c>json-links.json</c> and <c>json-pins.json</c> in the
/// workspace root; those files are copied into the store once (see <see cref="Smoke.Storage.KvStores.ImportRootFile"/>)
/// and left where they are as the rollback. Neither is ever synced: they name folders on this PC
/// (<see cref="Smoke.Sync.DataSync.LocalOnly"/>).
/// </remarks>
public sealed class JsonFileStore
{
    private const string LinksKey = Smoke.Storage.RootDocuments.JsonLinksKey;
    private const string PinsKey = Smoke.Storage.RootDocuments.JsonPinsKey;

    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly Smoke.Storage.IKvStore _kv;

    // Where the two documents used to sit as loose files, next to the store rather than inside its data folder.
    private readonly string _legacyRoot;

    private readonly List<string> _links;

    // Form pins per file, kept as opaque JSON: [{ path: [..], name?, rule?, asText? }].
    private readonly Dictionary<string, JsonNode> _pins;

    public JsonFileStore() : this(Smoke.Data.KvStore.Shared, Smoke.Data.AppDir.Root) { }

    /// <summary>The store the documents live in, and the folder their old files sit in - separate so a test can use a temporary workspace.</summary>
    internal JsonFileStore(Smoke.Storage.IKvStore store, string legacyRoot)
    {
        _kv = store;
        _legacyRoot = legacyRoot;
        ImportOnce();
        _links = Load();
        _pins = LoadPins();
    }

    // The old files are read once, here, so a value written after them is never replaced by an older file.
    private void ImportOnce()
    {
        _kv.ImportRootFile(LinksKey, Path.Combine(_legacyRoot, "json-links.json"));
        _kv.ImportRootFile(PinsKey, Path.Combine(_legacyRoot, "json-pins.json"));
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

    private Dictionary<string, JsonNode> LoadPins()
    {
        var map = new Dictionary<string, JsonNode>(StringComparer.OrdinalIgnoreCase);
        var (value, _) = _kv.Get(PinsKey);
        if (value.ValueKind == JsonValueKind.Object)
            foreach (var entry in value.EnumerateObject())
                if (entry.Value.ValueKind != JsonValueKind.Null)
                    map[entry.Name] = JsonNode.Parse(entry.Value.GetRawText())!;
        return map;
    }

    private void SavePins()
    {
        try
        {
            var obj = new JsonObject();
            foreach (var (k, v) in _pins) obj[k] = v.DeepClone();
            _kv.Put(PinsKey, JsonDocument.Parse(obj.ToJsonString(Indented)).RootElement.Clone());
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
        JsonFile.WriteAtomic(full, text);
    }

    /// <summary>
    /// Replaces one value in the file's original text, leaving every other byte
    /// (comments, spacing, key order, number formats) untouched.
    /// </summary>
    public void SetValue(string path, JsonElement[] keys, JsonElement value)
    {
        var full = RequireLink(path);
        var raw = File.ReadAllBytes(full);
        var bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
        var bytes = bom ? raw[3..] : raw;

        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        });
        if (!reader.Read() || !Seek(ref reader, keys, 0, out var start, out var end))
            throw new InvalidOperationException("That value was not found in the file.");

        var replacement = System.Text.Encoding.UTF8.GetBytes(value.GetRawText());
        var result = new byte[bytes.Length - (int)(end - start) + replacement.Length];
        Buffer.BlockCopy(bytes, 0, result, 0, (int)start);
        Buffer.BlockCopy(replacement, 0, result, (int)start, replacement.Length);
        Buffer.BlockCopy(bytes, (int)end, result, (int)start + replacement.Length, bytes.Length - (int)end);

        JsonFile.WriteAtomic(full, bom ? new byte[] { 0xEF, 0xBB, 0xBF }.Concat(result).ToArray() : result);
    }

    // The reader is on the first token of the current value.
    private static bool Seek(ref Utf8JsonReader r, JsonElement[] keys, int i, out long start, out long end)
    {
        start = end = 0;
        if (i == keys.Length)
        {
            start = r.TokenStartIndex;
            r.Skip();
            end = r.BytesConsumed;
            return true;
        }

        var key = keys[i];
        if (r.TokenType == JsonTokenType.StartObject)
        {
            var wanted = key.ValueKind == JsonValueKind.String ? key.GetString() : key.GetRawText();
            while (r.Read() && r.TokenType == JsonTokenType.PropertyName)
            {
                var name = r.GetString();
                r.Read();
                if (name == wanted) return Seek(ref r, keys, i + 1, out start, out end);
                r.Skip();
            }
        }
        else if (r.TokenType == JsonTokenType.StartArray && key.ValueKind == JsonValueKind.Number)
        {
            var wanted = key.GetInt32();
            var index = 0;
            while (r.Read() && r.TokenType != JsonTokenType.EndArray)
            {
                if (index++ == wanted) return Seek(ref r, keys, i + 1, out start, out end);
                r.Skip();
            }
        }
        return false;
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

    private List<string> Load()
    {
        var (value, _) = _kv.Get(LinksKey);
        if (value.ValueKind != JsonValueKind.Array) return new List<string>();
        return value.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .ToList();
    }

    private void Save()
    {
        try
        {
            _kv.Put(LinksKey, JsonSerializer.SerializeToElement(_links, Indented));
        }
        catch
        {
            // Persistence is best effort.
        }
    }
}
