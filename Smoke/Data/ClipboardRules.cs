using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Smoke.Data;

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
/// Rules for the clipboard history, and the reader for the files it was kept in before <see cref="ClipboardTable"/>. No WPF
/// or Win32 calls here, so the rules can be tested on their own.
/// </summary>
internal static class ClipboardRules
{
    public const int Max = 200;
    public const int MaxLen = 20_000;

    /// <summary>
    /// Adds a copied text at the top. A text already in the list moves to the top instead of being added twice.
    /// When the list is full, the oldest unpinned entries go first. Pinned entries are never dropped.
    /// Returns the entry now at the top, so the caller can save it.
    /// </summary>
    public static ClipEntry Add(List<ClipEntry> items, string text, DateTime utcNow)
    {
        var existing = items.FirstOrDefault(i => i.Text == text);
        var top = existing ?? new ClipEntry { Text = text };
        items.Remove(top);
        top.TimeUtc = utcNow;
        items.Insert(0, top);
        Trim(items);
        return top;
    }

    /// <summary>Unpinned entries are removed this long after they were last copied. Pinned entries are kept.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    /// <summary>Removes unpinned entries last copied more than MaxAge before utcNow. Returns the ids of the removed entries.</summary>
    public static List<string> RemoveExpired(List<ClipEntry> items, DateTime utcNow)
    {
        var cutoff = utcNow - MaxAge;
        var ids = items.Where(i => !i.Pinned && i.TimeUtc < cutoff).Select(i => i.Id).ToList();
        if (ids.Count > 0) items.RemoveAll(i => ids.Contains(i.Id));
        return ids;
    }

    /// <summary>
    /// One change in the old history log: each copy, pin, removal or pause change appended one record, and a "state"
    /// record held a full snapshot.
    /// </summary>
    internal sealed class Record
    {
        public string Op { get; set; } = string.Empty; // state | top | del | pin | pause
        public ClipEntry? Entry { get; set; }          // top
        public string? Id { get; set; }                // del, pin
        public bool Flag { get; set; }                 // pin (pinned), pause (paused)
        public List<ClipEntry>? Items { get; set; }    // state
    }

    /// <summary>
    /// Reads the history an older version saved, without changing it: the log at <paramref name="path"/>, one
    /// DPAPI-encrypted, base64 record per line, replayed in order, or the single file from before it when there is no
    /// log. A torn last line (a crash during an append) is dropped. A bad line before the last one sets the file aside.
    /// </summary>
    public static ClipboardState ReadOld(string path, string legacyPath)
    {
        if (!File.Exists(path)) return LoadLegacy(legacyPath);

        var lines = File.ReadAllLines(path);
        var state = new ClipboardState();
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            Record? record;
            try { record = Decode(lines[i]); }
            catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException)
            {
                if (i == lines.Length - 1) break; // torn last line
                JsonFile.SetAside(path);
                return new ClipboardState();
            }
            if (record != null) Apply(state, record);
        }
        return state;
    }

    /// <summary>Applies one record to the replayed state. Top runs the same trim rule as <see cref="Add"/>.</summary>
    private static void Apply(ClipboardState state, Record r)
    {
        switch (r.Op)
        {
            case "state": state.Items = r.Items ?? new List<ClipEntry>(); state.Paused = false; break;
            case "top":
                if (r.Entry is null) break;
                state.Items.RemoveAll(i => i.Id == r.Entry.Id);
                state.Items.Insert(0, r.Entry);
                Trim(state.Items);
                break;
            case "del": state.Items.RemoveAll(i => i.Id == r.Id); break;
            case "pin": { var i = state.Items.FirstOrDefault(x => x.Id == r.Id); if (i != null) i.Pinned = r.Flag; break; }
            case "pause": state.Paused = r.Flag; break;
        }
    }

    /// <summary>Drops the oldest unpinned entries while the list is over <see cref="Max"/>. Shared by Add and log replay.</summary>
    private static void Trim(List<ClipEntry> items)
    {
        while (items.Count > Max)
        {
            var drop = items.FindLastIndex(i => !i.Pinned);
            if (drop < 0) break;
            items.RemoveAt(drop);
        }
    }

    private static ClipboardState LoadLegacy(string legacyPath)
    {
        if (!File.Exists(legacyPath)) return new ClipboardState();
        var text = File.ReadAllText(legacyPath).Trim();
        if (text.Length == 0) return new ClipboardState();

        try
        {
            var json = ProtectedData.Unprotect(Convert.FromBase64String(text), null, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<ClipboardState>(json) ?? new ClipboardState();
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException) { }

        List<ClipEntry>? plain = null;
        try { plain = JsonSerializer.Deserialize<List<ClipEntry>>(text); }
        catch (JsonException) { }
        if (plain != null) return new ClipboardState { Items = plain };

        JsonFile.SetAside(legacyPath);
        return new ClipboardState();
    }

    /// <summary>One line of the old log. Only the tests write one now.</summary>
    internal static string Encode(Record record)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(record);
        return Convert.ToBase64String(ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser));
    }

    private static Record? Decode(string line)
    {
        var json = ProtectedData.Unprotect(Convert.FromBase64String(line), null, DataProtectionScope.CurrentUser);
        return JsonSerializer.Deserialize<Record>(json);
    }
}
