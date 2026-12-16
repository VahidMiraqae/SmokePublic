using System.IO;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.Storage;

/// <summary>
/// One JSON file per key, in one folder. This is the storage behind the app's settings and lists: the folder is
/// &lt;workspace data root&gt;\data and the key is the file name. Reads are answered from an in-memory copy that is
/// loaded once, so a page that reads the same key on every tick does not touch the disk.
/// </summary>
/// <remarks>
/// The folder comes from the constructor, so a test can point a store at a temporary folder. The static
/// <see cref="KvStore"/> is the process-wide instance over the active workspace's folder.
/// </remarks>
public sealed class KvFileStore : IKvStore
{
    private readonly string _dir;

    // Files that All() could not read. Writes to them are refused, so an in-memory copy that never saw the file
    // cannot replace it. Kept for the life of the store, because a later read would not tell whether a page that
    // loaded without the file is still open.
    private readonly HashSet<string> _unreadable = new(StringComparer.OrdinalIgnoreCase);

    // In-memory copy of every readable file, keyed by file name without extension. Loaded once; writes keep it current.
    private sealed record Entry(string Text, string Tag, JsonElement Value);
    private Dictionary<string, Entry>? _map;
    private readonly object _lock = new();

    public KvFileStore(string dir) => _dir = dir;

    private string PathFor(string key) => Path.Combine(_dir, KvKeys.Normalize(key) + ".json");

    public Dictionary<string, JsonElement> All()
    {
        lock (_lock)
            return Map().ToDictionary(kv => kv.Key, kv => kv.Value.Value);
    }

    /// <summary>Reads every file once. Unparseable files are set aside; unreadable ones are marked so writes to them are refused.</summary>
    private Dictionary<string, Entry> Map()
    {
        if (_map is not null) return _map;
        var map = new Dictionary<string, Entry>();
        if (Directory.Exists(_dir))
        {
            foreach (var file in Directory.GetFiles(_dir, "*.json"))
            {
                try
                {
                    var text = File.ReadAllText(file);
                    map[Path.GetFileNameWithoutExtension(file)] = new Entry(text, KvKeys.Tag(text), Parse(text));
                }
                catch (JsonException) { JsonFile.SetAside(file); }
                catch { _unreadable.Add(Path.GetFullPath(file)); } // locked or unreadable right now
            }
        }
        _map = map;
        return map;
    }

    /// <summary>Keeps the in-memory copy in step with a file just written. Text that does not parse is dropped, so Get reads the file as before.</summary>
    private void Remember(string key, string text)
    {
        var name = KvKeys.Normalize(key);
        try { Map()[name] = new Entry(text, KvKeys.Tag(text), Parse(text)); }
        catch (JsonException) { Map().Remove(name); }
    }

    /// <summary>Stores the value and returns its version tag.</summary>
    public string Put(string key, JsonElement value)
    {
        lock (_lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            var text = value.GetRawText();
            JsonFile.WriteAtomic(path, text);
            Remember(key, text);
            return KvKeys.Tag(text);
        }
    }

    /// <summary>Returns the stored value (null when absent) and a version tag that changes whenever the stored text changes.</summary>
    public (JsonElement Value, string Tag) Get(string key)
    {
        lock (_lock)
        {
            if (Map().TryGetValue(KvKeys.Normalize(key), out var hit)) return (hit.Value, hit.Tag);
            var path = PathFor(key);
            var text = File.Exists(path) ? File.ReadAllText(path) : null;
            if (text is null) return (Parse(null), KvKeys.Tag(null));
            try { return (Parse(text), KvKeys.Tag(text)); }
            catch (JsonException) { JsonFile.SetAside(path); return (Parse(null), KvKeys.Tag(null)); }
        }
    }

    /// <summary>Writes only if the stored text still has the version the caller read, and returns the new version tag. Otherwise throws <see cref="KvConflictException"/>.</summary>
    public string PutIfMatch(string key, JsonElement value, string tag)
    {
        lock (_lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            var current = File.Exists(path) ? File.ReadAllText(path) : null;
            if (!string.Equals(KvKeys.Tag(current), tag, StringComparison.OrdinalIgnoreCase)) throw new KvConflictException();
            var text = value.GetRawText();
            JsonFile.WriteAtomic(path, text);
            Remember(key, text);
            return KvKeys.Tag(text);
        }
    }

    /// <summary>Deletes the stored value. Does nothing when the key is absent.</summary>
    public void Remove(string key)
    {
        lock (_lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            if (File.Exists(path)) File.Delete(path);
            Map().Remove(KvKeys.Normalize(key));
        }
    }

    /// <summary>Read-modify-write under the store lock. The callback gets the stored text (null when absent) and returns the new text, or null to leave the file unchanged.</summary>
    public void Update(string key, Func<string?, string?> change)
    {
        lock (_lock)
        {
            var path = PathFor(key);
            RefuseIfUnreadable(key, path);
            var current = File.Exists(path) ? File.ReadAllText(path) : null;
            var next = change(current);
            if (next is not null)
            {
                JsonFile.WriteAtomic(path, next);
                Remember(key, next);
            }
        }
    }

    private void RefuseIfUnreadable(string key, string path)
    {
        if (_unreadable.Contains(Path.GetFullPath(path)))
            throw new KvUnavailableException($"'{key}' could not be read when Smoke started, so it is not saved. Close any program that has the file open, then restart Smoke.");
    }

    /// <summary>
    /// The keys in the folder, from the file names rather than from the in-memory copy: a file that cannot be parsed
    /// is still a stored item, exactly as it was when the transfer page listed the folder itself. Dot-prefixed names
    /// are marker files (the SQLite import marker, for example), never keys.
    /// </summary>
    public IReadOnlyList<string> Keys()
    {
        var found = new List<string>();
        try
        {
            if (!Directory.Exists(_dir)) return found;
            foreach (var file in Directory.GetFiles(_dir, "*.json"))
                if (!Path.GetFileName(file).StartsWith('.'))
                    found.Add(Path.GetFileNameWithoutExtension(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new KvUnavailableException($"The stored files in '{_dir}' could not be read: {ex.Message}");
        }
        return found;
    }

    /// <summary>The size of the stored file in bytes, or 0 when the key has no file.</summary>
    public long Size(string key)
    {
        var path = PathFor(key);
        try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new KvUnavailableException($"'{key}' could not be measured: {ex.Message}");
        }
    }

    /// <summary>A folder needs nothing to close; the store keeps no handle open.</summary>
    public void Dispose() { }

    private static JsonElement Parse(string? text)
    {
        using var doc = JsonDocument.Parse(text ?? "null");
        return doc.RootElement.Clone();
    }
}
