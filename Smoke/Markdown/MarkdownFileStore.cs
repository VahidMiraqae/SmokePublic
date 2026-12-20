using System.IO;
using System.Text.Json;
using Smoke.Data;

namespace Smoke.Markdown;

/// <summary>
/// Remembers the markdown files the user opened in the preview and reads/writes them.
/// Only remembered files can be read or written, so the API cannot be used to
/// touch arbitrary paths.
/// </summary>
public sealed class MarkdownFileStore
{
    private static readonly string StorePath = Path.Combine(Smoke.Data.AppDir.Root, "markdown-links.json");

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly object _lock = new();
    private readonly List<string> _links;

    public MarkdownFileStore() => _links = Load();

    public IReadOnlyList<string> GetLinks()
    {
        lock (_lock) return _links.ToList();
    }

    public void AddLink(string path)
    {
        var full = Normalize(path);
        if (!File.Exists(full)) throw new FileNotFoundException("File not found.", full);
        if (!full.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only .md files can be opened.");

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

    /// <summary>Reads a remembered markdown file as text.</summary>
    public string Read(string path)
    {
        var full = RequireLink(path);
        return File.ReadAllText(full);
    }

    /// <summary>Writes new content for a remembered markdown file.</summary>
    public void Write(string path, string content)
    {
        var full = RequireLink(path);
        JsonFile.WriteAtomic(full, content ?? string.Empty);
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

    private static List<string> Load() =>
        Smoke.Data.JsonFile.LoadOrDefault(StorePath, () => new List<string>());

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            JsonFile.WriteAtomic(StorePath, JsonSerializer.Serialize(_links, Indented));
        }
        catch
        {
            // Persistence is best effort.
        }
    }
}