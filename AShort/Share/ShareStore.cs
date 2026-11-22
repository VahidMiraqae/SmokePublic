using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using AShort.Data;

namespace AShort.Share;

/// <summary>A named folder tree that can be browsed and downloaded by other machines on the LAN.</summary>
public sealed class ShareRecord
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

internal sealed class ShareDocument
{
    public bool ServerOn { get; set; }
    public List<ShareRecord> Shares { get; set; } = new();
}

/// <summary>
/// Holds the share list (%LocalAppData%\AShort\Share\shares.json) and the uploaded files
/// under %LocalAppData%\AShort\Share\&lt;shareId&gt;. Share ids are random, so a link is the only
/// thing needed to reach a share; every path that comes from a request is resolved and checked
/// against the share's own folder before it touches the disk.
/// </summary>
public sealed class ShareStore
{
    private readonly string _root;
    private readonly string _filePath;
    private readonly object Lock = new();

    private ShareDocument? _doc;

    /// <param name="root">Folder that holds shares.json and one folder per share. Defaults to %LocalAppData%\AShort\Share.</param>
    public ShareStore(string? root = null)
    {
        _root = root ?? Path.Combine(AppDir.Root, "Share");
        _filePath = Path.Combine(_root, "shares.json");
    }

    private ShareDocument Doc()
    {
        if (_doc != null) return _doc;
        try { _doc = File.Exists(_filePath) ? JsonSerializer.Deserialize<ShareDocument>(File.ReadAllText(_filePath)) ?? new() : new(); }
        catch (JsonException) { JsonFile.SetAside(_filePath); _doc = new(); }
        return _doc;
    }

    private void Save() => JsonFile.WriteAtomic(_filePath, JsonSerializer.Serialize(Doc()));

    /// <summary>Folder a share's files live in. Ids are validated first, so this can never escape the share root.</summary>
    public string RootFor(string shareId)
    {
        if (!IsValidId(shareId)) throw new InvalidOperationException("Unknown share.");
        return Path.Combine(_root, shareId);
    }

    public static bool IsValidId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length is >= 8 and <= 32 && id.All(char.IsAsciiLetterOrDigit);

    // --- Share list -------------------------------------------------------------

    public List<ShareRecord> List()
    {
        lock (Lock) return Doc().Shares.OrderBy(s => s.CreatedUtc).ToList();
    }

    public ShareRecord? Find(string id)
    {
        lock (Lock) return Doc().Shares.FirstOrDefault(s => s.Id == id);
    }

    public ShareRecord Create(string? name)
    {
        var label = (name ?? string.Empty).Trim();
        if (label.Length > 120) throw new InvalidOperationException("Share name is too long.");
        var share = new ShareRecord
        {
            Id = NewId(),
            Name = label.Length == 0 ? "Shared files" : label,
        };
        lock (Lock)
        {
            Directory.CreateDirectory(RootFor(share.Id));
            Doc().Shares.Add(share);
            Save();
        }
        return share;
    }

    public void Rename(string id, string? name)
    {
        var label = (name ?? string.Empty).Trim();
        if (label.Length == 0 || label.Length > 120) throw new InvalidOperationException("Share name must be 1-120 characters.");
        lock (Lock)
        {
            var share = Doc().Shares.FirstOrDefault(s => s.Id == id) ?? throw new InvalidOperationException("Unknown share.");
            share.Name = label;
            Save();
        }
    }

    /// <summary>Removes the share and everything uploaded into it. Uploads are copies, so this is a hard delete.</summary>
    public void Delete(string id)
    {
        lock (Lock)
        {
            if (!Doc().Shares.Any(s => s.Id == id)) throw new InvalidOperationException("Unknown share.");
            // Files go first: if one is locked the share stays listed, so the delete can be retried.
            var root = RootFor(id);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            Doc().Shares.RemoveAll(s => s.Id == id);
            Save();
        }
    }

    // --- Server on/off ----------------------------------------------------------

    public bool ServerOn
    {
        get { lock (Lock) return Doc().ServerOn; }
        set { lock (Lock) { if (Doc().ServerOn == value) return; Doc().ServerOn = value; Save(); } }
    }

    // --- Browsing and writing files --------------------------------------------

    /// <summary>Turns a request-supplied relative path into a full path inside the share's folder.</summary>
    public string Resolve(string shareId, string? relative)
    {
        var root = Path.GetFullPath(RootFor(shareId));
        var rel = (relative ?? string.Empty).Replace('\\', '/');
        var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var clean = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (part is "." or "..") throw new InvalidOperationException("Path is outside the share.");
            clean.Add(CheckName(part));
        }

        var full = Path.GetFullPath(Path.Combine(new[] { root }.Concat(clean).ToArray()));
        if (full != root && !full.StartsWith(root + Path.DirectorySeparatorChar))
            throw new InvalidOperationException("Path is outside the share.");
        return full;
    }

    private static string CheckName(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException($"Invalid name: {name}");
        // A leading dot hides the entry; Windows silently drops a trailing dot or space.
        if (name[0] == '.' || name[^1] is '.' or ' ')
            throw new InvalidOperationException($"Invalid name: {name}");
        if (name.Length > 200) throw new InvalidOperationException($"Name is too long: {name}");
        const string reserved = "CON PRN AUX NUL COM1 COM2 COM3 COM4 COM5 COM6 COM7 COM8 COM9 LPT1 LPT2 LPT3 LPT4 LPT5 LPT6 LPT7 LPT8 LPT9";
        // Device names are reserved with any extension too: "CON.txt" would write to the console.
        if (reserved.Split(' ').Contains(name.Split('.')[0], StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Reserved name: {name}");
        return name;
    }

    public sealed record Entry(string Name, string Path, bool IsDir, long Size, DateTime ModifiedUtc);

    /// <summary>One folder level: folders first, then files, both by name.</summary>
    public List<Entry> List(string shareId, string? relative)
    {
        var root = Path.GetFullPath(RootFor(shareId));
        var full = Resolve(shareId, relative);
        if (!Directory.Exists(full)) throw new InvalidOperationException("Folder not found.");

        var prefix = RelativePrefix(root, full);
        var entries = new List<Entry>();
        foreach (var dir in Directory.GetDirectories(full))
        {
            var name = Path.GetFileName(dir);
            if (name.StartsWith('.')) continue;
            entries.Add(new Entry(name, Join(prefix, name), true, 0, Directory.GetLastWriteTimeUtc(dir)));
        }
        foreach (var file in Directory.GetFiles(full))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith('.')) continue;
            long size;
            try { size = new FileInfo(file).Length; } catch { size = 0; }
            entries.Add(new Entry(name, Join(prefix, name), false, size, File.GetLastWriteTimeUtc(file)));
        }
        return entries.OrderBy(e => e.IsDir ? 0 : 1).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Creates a folder. A taken name gets " (2)", " (3)"... after it, as Explorer does. Returns the share-relative path.</summary>
    public string CreateFolder(string shareId, string? relative, string? name)
    {
        var parent = Resolve(shareId, relative);
        if (!Directory.Exists(parent)) throw new InvalidOperationException("Folder not found.");
        var label = CheckName((name ?? string.Empty).Trim());
        var target = FreeNames(parent, label, keepExtension: false).First(p => !File.Exists(p) && !Directory.Exists(p));
        Directory.CreateDirectory(target);
        return RelativePrefix(Path.GetFullPath(RootFor(shareId)), target);
    }

    /// <summary>Deletes one file or folder (with its contents) inside a share.</summary>
    public void DeleteItem(string shareId, string? relative)
    {
        var full = Resolve(shareId, relative);
        if (full == Path.GetFullPath(RootFor(shareId))) throw new InvalidOperationException("Cannot delete the share root.");
        if (File.Exists(full)) File.Delete(full);
        else if (Directory.Exists(full)) Directory.Delete(full, recursive: true);
        else throw new InvalidOperationException("Item not found.");
    }

    /// <summary>Renames one file or folder in place. Returns its share-relative path after the rename.</summary>
    public string RenameItem(string shareId, string? relative, string? newName)
    {
        var root = Path.GetFullPath(RootFor(shareId));
        var full = Resolve(shareId, relative);
        if (full == root) throw new InvalidOperationException("Cannot rename the share root.");
        var name = CheckName((newName ?? string.Empty).Trim());
        var target = Path.Combine(Path.GetDirectoryName(full)!, name);
        if (target == full) return RelativePrefix(root, full);
        // On Windows a name that differs only by case is the same item, so it is a rename, not a clash.
        var sameItem = string.Equals(target, full, StringComparison.OrdinalIgnoreCase);
        if (!sameItem && (File.Exists(target) || Directory.Exists(target)))
            throw new InvalidOperationException($"\"{name}\" already exists here.");
        if (File.Exists(full)) File.Move(full, target);
        else if (Directory.Exists(full)) Directory.Move(full, target);
        else throw new InvalidOperationException("Item not found.");
        return RelativePrefix(root, target);
    }

    /// <summary>
    /// Saves an uploaded file under the given relative path, creating folders as needed.
    /// A name already taken gets " (2)", " (3)"... before the extension, as Explorer does.
    /// Returns the stored relative path.
    /// </summary>
    public async Task<string> SaveUploadAsync(string shareId, string? relativeDir, string fileName, Stream content)
    {
        var dir = Resolve(shareId, relativeDir);
        Directory.CreateDirectory(dir);

        var name = CheckName((fileName ?? string.Empty).Trim());
        // Written under a hidden temp name first: a failed or cancelled upload leaves no half file behind,
        // and nothing shows in listings or zips while the file is still arriving.
        var temp = Path.Combine(dir, $".{Guid.NewGuid():N}.part");
        try
        {
            await using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                await content.CopyToAsync(fs);

            foreach (var candidate in FreeNames(dir, name, keepExtension: true))
            {
                // Moving without overwrite makes the choice of name atomic: a name taken meanwhile is skipped.
                try
                {
                    File.Move(temp, candidate);
                    return RelativePrefix(Path.GetFullPath(RootFor(shareId)), candidate);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                                           && (File.Exists(candidate) || Directory.Exists(candidate)))
                {
                    // Taken by now: try the next number.
                }
            }
            throw new InvalidOperationException("No free file name.");
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { }
        }
    }

    public static string Join(string prefix, string name) => prefix.Length == 0 ? name : $"{prefix}/{name}";

    /// <summary>
    /// The share folder an uploaded file goes into: the folder it was uploaded into, plus the folder the
    /// browser sent with it (a picked or dropped folder tree, relative to that target).
    /// </summary>
    public static string UploadFolder(string? target, string? folder)
    {
        var sub = string.IsNullOrEmpty(folder) ? null : Path.GetDirectoryName(folder.Replace('\\', '/'))?.Replace('\\', '/');
        return string.IsNullOrEmpty(sub) ? (target ?? string.Empty) : Join(target ?? string.Empty, sub);
    }

    /// <summary>
    /// Candidate names in order: the name itself, then "name (2)", "name (3)"... With keepExtension the number
    /// goes before the extension, so "photo.jpg" becomes "photo (2).jpg".
    /// </summary>
    private static IEnumerable<string> FreeNames(string dir, string name, bool keepExtension)
    {
        yield return Path.Combine(dir, name);
        var stem = keepExtension ? Path.GetFileNameWithoutExtension(name) : name;
        var ext = keepExtension ? Path.GetExtension(name) : string.Empty;
        for (var i = 2; ; i++) yield return Path.Combine(dir, $"{stem} ({i}){ext}");
    }

    /// <summary>Share-relative, '/'-separated path for a full path.</summary>
    private static string RelativePrefix(string root, string full)
    {
        if (full == root) return string.Empty;
        var rel = full.StartsWith(root + Path.DirectorySeparatorChar) ? full[(root.Length + 1)..] : string.Empty;
        return rel.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
    }

    private string NewId()
    {
        const string alphabet = "abcdefghijkmnpqrstuvwxyz23456789";
        var span = new char[10];
        while (true)
        {
            for (var i = 0; i < span.Length; i++) span[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            var candidate = new string(span);
            if (!IsValidId(candidate)) continue;
            lock (Lock) if (!Doc().Shares.Any(s => s.Id == candidate)) return candidate;
        }
    }
}
