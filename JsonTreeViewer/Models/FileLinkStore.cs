using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace JsonTreeViewer.Models;

/// <summary>
/// Persists the list of remembered file links to a JSON file under the user's
/// local application data folder so links survive between sessions.
/// </summary>
public sealed class FileLinkStore
{
    private readonly string _storePath;

    public FileLinkStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JsonTreeViewer",
            "links.json"))
    {
    }

    public FileLinkStore(string storePath)
    {
        _storePath = storePath;
    }

    public List<FileLink> Load()
    {
        try
        {
            if (!File.Exists(_storePath))
            {
                return new List<FileLink>();
            }

            var json = File.ReadAllText(_storePath);
            return JsonSerializer.Deserialize<List<FileLink>>(json) ?? new List<FileLink>();
        }
        catch
        {
            // A corrupt or unreadable store should never crash the app.
            return new List<FileLink>();
        }
    }

    public void Save(IEnumerable<FileLink> links)
    {
        try
        {
            var directory = Path.GetDirectoryName(_storePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(links, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_storePath, json);
        }
        catch
        {
            // Persistence failures are non-fatal.
        }
    }
}
