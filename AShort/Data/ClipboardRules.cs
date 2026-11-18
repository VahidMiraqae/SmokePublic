using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace AShort.Data;

/// <summary>One copied text in the clipboard history.</summary>
public sealed class ClipEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = string.Empty;
    public bool Pinned { get; set; }
    public DateTime TimeUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>What is saved for the clipboard history: the entries, newest first, and whether capture is paused.</summary>
public sealed class ClipboardState
{
    public List<ClipEntry> Items { get; set; } = new();
    public bool Paused { get; set; }
}

/// <summary>
/// Rules and file handling for the clipboard history. No WPF or Win32 calls here, so the rules can be tested on their own.
/// </summary>
internal static class ClipboardRules
{
    public const int Max = 200;
    public const int MaxLen = 20_000;

    /// <summary>
    /// Adds a copied text at the top. A text already in the list moves to the top instead of being added twice.
    /// When the list is full, the oldest unpinned entries go first. Pinned entries are never dropped.
    /// </summary>
    public static void Add(List<ClipEntry> items, string text, DateTime utcNow)
    {
        var existing = items.FirstOrDefault(i => i.Text == text);
        if (existing != null) { items.Remove(existing); existing.TimeUtc = utcNow; items.Insert(0, existing); }
        else items.Insert(0, new ClipEntry { Text = text, TimeUtc = utcNow });
        while (items.Count > Max)
        {
            var drop = items.FindLastIndex(i => !i.Pinned);
            if (drop < 0) break;
            items.RemoveAt(drop);
        }
    }

    /// <summary>Unpinned entries are removed this long after they were last copied. Pinned entries are kept.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    /// <summary>Removes unpinned entries last copied more than MaxAge before utcNow. Returns true if any were removed.</summary>
    public static bool RemoveExpired(List<ClipEntry> items, DateTime utcNow)
    {
        var cutoff = utcNow - MaxAge;
        return items.RemoveAll(i => !i.Pinned && i.TimeUtc < cutoff) > 0;
    }

    /// <summary>
    /// Reads the saved history. The file holds the JSON encrypted with DPAPI for this Windows account, base64 encoded,
    /// the same way the Vault stores secrets. A plain-text list from an earlier version is read and saved encrypted at once.
    /// A file that cannot be read is set aside, so it is never overwritten.
    /// </summary>
    public static ClipboardState Load(string path)
    {
        if (!File.Exists(path)) return new ClipboardState();
        var text = File.ReadAllText(path).Trim();
        if (text.Length == 0) return new ClipboardState();

        try
        {
            var json = ProtectedData.Unprotect(Convert.FromBase64String(text), null, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<ClipboardState>(json) ?? new ClipboardState();
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException) { }

        List<ClipEntry>? legacy = null;
        try { legacy = JsonSerializer.Deserialize<List<ClipEntry>>(text); }
        catch (JsonException) { }
        if (legacy != null)
        {
            var migrated = new ClipboardState { Items = legacy };
            Save(path, migrated);
            return migrated;
        }

        JsonFile.SetAside(path);
        return new ClipboardState();
    }

    public static void Save(string path, ClipboardState state)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(state);
        var encrypted = ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser);
        JsonFile.WriteAtomic(path, Convert.ToBase64String(encrypted));
    }
}
