using System.IO;
using System.Text.Json;

namespace Smoke.Data;

/// <summary>
/// What the disk page last measured, and what the page has emptied. Sizes are kept on disk because measuring
/// C:\Windows\WinSxS or the container layers takes minutes and the page has to open in under two seconds; a stale
/// number with its age next to it is better than a spinner, and the refresh button is what pays for a new one.
/// </summary>
public static class DiskStore
{
    public sealed record Sizes(DateTime MeasuredAt, Dictionary<string, Item> Items);

    public sealed record Item(long Bytes, long Files, bool Shared, bool Complete);

    public sealed record Change(long Id, DateTime At, string What, string Detail);

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // The cleared-folder log is append-only and the page reads only its newest lines, so the file is trimmed once it
    // gets large: the newest MaxChanges records are kept. Trimming renumbers the ids (they are line numbers), which the
    // page only uses to key a row.
    private const int MaxChanges = 500;
    private const long TrimOverBytes = 256 * 1024;

    // One record per line, unlike sizes.json: Changes() reads the file line by line, so an indented record can never
    // be parsed back. sizes.json keeps its indentation because the whole file is read at once.
    private static readonly JsonSerializerOptions LineJson = new(JsonSerializerDefaults.Web);

    private static string Folder
    {
        get
        {
            var path = Path.Combine(AppDir.Root, "Disk");
            Directory.CreateDirectory(path);
            return path;
        }
    }

    private static string SizesPath => Path.Combine(Folder, "sizes.json");
    private static string ChangesPath => Path.Combine(Folder, "changes.jsonl");

    public static Sizes? Read()
    {
        lock (Gate)
        {
            if (!File.Exists(SizesPath)) return null;
            try { return JsonSerializer.Deserialize<Sizes>(File.ReadAllText(SizesPath), Json); }
            catch (IOException) { return null; } // locked or unreadable right now; a later read tries again
            // Text that does not parse is set aside, so the write below cannot overwrite what is there.
            catch (JsonException) { try { JsonFile.SetAside(SizesPath); } catch (IOException) { } return null; }
        }
    }

    public static void Write(Dictionary<string, Item> items)
    {
        lock (Gate)
        {
            var sizes = new Sizes(DateTime.Now, items);
            JsonFile.WriteAtomic(SizesPath, JsonSerializer.Serialize(sizes, Json));
        }
    }

    public static void Log(string what, string detail)
    {
        lock (Gate)
        {
            var change = new Change(0, DateTime.Now, what, detail);
            var line = JsonSerializer.Serialize(change, LineJson) + Environment.NewLine;
            try
            {
                File.AppendAllText(ChangesPath, line);
                Trim();
            }
            catch (IOException) { }
        }
    }

    /// <summary>Rewrites the log with only its newest lines, but only once it has grown worth the rewrite. Best
    /// effort: the records it keeps are all the page ever reads, so a trim that fails only delays the cleanup.</summary>
    private static void Trim()
    {
        try
        {
            if (new FileInfo(ChangesPath).Length <= TrimOverBytes) return;
            var lines = File.ReadAllLines(ChangesPath);
            if (lines.Length <= MaxChanges) return;
            JsonFile.WriteAtomic(ChangesPath, string.Join(Environment.NewLine, lines[^MaxChanges..]) + Environment.NewLine);
        }
        catch (Exception ex)
        {
            Smoke.Services.ErrorLog.WriteOnce("DiskLogTrim", ex);
        }
    }

    /// <summary>The most recent changes, newest first. The id is the line number, so it is stable across reads.</summary>
    public static List<Change> Changes(int take)
    {
        lock (Gate)
        {
            if (!File.Exists(ChangesPath)) return new List<Change>();
            string[] lines;
            try { lines = File.ReadAllLines(ChangesPath); }
            catch (IOException) { return new List<Change>(); }

            var items = new List<Change>();
            for (var i = lines.Length - 1; i >= 0 && items.Count < take; i--)
            {
                if (lines[i].Trim().Length == 0) continue;
                try
                {
                    var change = JsonSerializer.Deserialize<Change>(lines[i], Json);
                    if (change is not null) items.Add(change with { Id = i + 1 });
                }
                catch (JsonException) { }
            }
            return items;
        }
    }
}
