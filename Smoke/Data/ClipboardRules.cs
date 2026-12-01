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
/// Rules and file handling for the clipboard history. No WPF or Win32 calls here, so the rules can be tested on their own.
/// </summary>
internal static class ClipboardRules
{
    public const int Max = 200;
    public const int MaxLen = 20_000;

    /// <summary>
    /// Adds a copied text at the top. A text already in the list moves to the top instead of being added twice.
    /// When the list is full, the oldest unpinned entries go first. Pinned entries are never dropped.
    /// Returns the entry now at the top, so the caller can log it.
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
    /// One change in the history log. The log is append-only: each copy, pin, removal or pause change appends one record,
    /// and a "state" record holds a full snapshot (written when the log is compacted or migrated).
    /// </summary>
    internal sealed class Record
    {
        public string Op { get; set; } = string.Empty; // state | top | del | pin | pause
        public ClipEntry? Entry { get; set; }          // top
        public string? Id { get; set; }                // del, pin
        public bool Flag { get; set; }                 // pin (pinned), pause (paused)
        public List<ClipEntry>? Items { get; set; }    // state
    }

    /// <summary>Compact the log once it holds this many more records than the live history needs.</summary>
    private const int CompactSlack = 500;

    /// <summary>
    /// Reads the saved history from the log at <paramref name="path"/>: one DPAPI-encrypted, base64 record per line, replayed in order.
    /// A torn last line (a crash during an append) is dropped and the log is compacted. A bad line before the last one
    /// sets the file aside, so it is never overwritten. When there is no log yet, the single-file history from earlier
    /// versions (<paramref name="legacyPath"/>) is read once and written to the log; the old file is then removed.
    /// </summary>
    public static ClipboardState Load(string path, string legacyPath)
    {
        if (!File.Exists(path))
        {
            var legacy = LoadLegacy(legacyPath);
            Compact(path, legacy);
            if (File.Exists(legacyPath)) File.Delete(legacyPath);
            return legacy;
        }
        if (File.Exists(legacyPath)) File.Delete(legacyPath); // left over after the log was written

        var lines = File.ReadAllLines(path);
        var state = new ClipboardState();
        var replayed = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            Record? record;
            try { record = Decode(lines[i]); }
            catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException)
            {
                if (i != lines.Length - 1) { JsonFile.SetAside(path); return new ClipboardState(); }
                Compact(path, state); // torn last line
                return state;
            }
            if (record != null) { Apply(state, record); replayed++; }
        }
        if (replayed > state.Items.Count * 2 + CompactSlack) Compact(path, state);
        return state;
    }

    /// <summary>Appends one change to the log. Each record is encrypted on its own, so a copy writes one short line.</summary>
    public static void AppendTop(string path, ClipEntry entry) => Append(path, new Record { Op = "top", Entry = entry });
    public static void AppendDelete(string path, string id) => Append(path, new Record { Op = "del", Id = id });
    public static void AppendPin(string path, string id, bool pinned) => Append(path, new Record { Op = "pin", Id = id, Flag = pinned });
    public static void AppendPaused(string path, bool paused) => Append(path, new Record { Op = "pause", Flag = paused });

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

    /// <summary>Rewrites the log as one snapshot record. Used for the first write, after a torn line, and for compaction.</summary>
    public static void Compact(string path, ClipboardState state)
    {
        var snapshot = new Record { Op = "state", Items = state.Items };
        var lines = new List<string> { Encode(snapshot) };
        if (state.Paused) lines.Add(Encode(new Record { Op = "pause", Flag = true }));
        JsonFile.WriteAtomic(path, string.Join('\n', lines) + "\n");
    }

    private static void Append(string path, Record record)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, Encode(record) + "\n");
    }

    private static string Encode(Record record)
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
