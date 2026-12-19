using System.IO;
using System.Linq;
using System.Text.Json;
using Smoke.Storage;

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

    // The cleared-folder log keeps its newest records and drops the rest. Kept in the workspace database (table
    // disk_changes) rather than in a file: the id then belongs to the record instead of being its line number, which a
    // file has to renumber every time it is trimmed, and dropping old rows costs one statement instead of rewriting
    // the file. The file is still what a workspace reads when the store is running on JSON files instead of a database.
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
    private static string ImportedPath => ChangesPath + ".imported";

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
            var table = Changes_();
            if (table is not null)
            {
                try
                {
                    table.Value.Add(DateTime.Now, what, detail);
                    table.Value.KeepNewest(MaxChanges);
                    return;
                }
                catch (Exception ex)
                {
                    // The table is the log: writing a copy into the file as well would bring the same record back a
                    // second time when the log is opened next, and the two would drift apart.
                    Smoke.Services.ErrorLog.WriteOnce("DiskLogWrite", ex);
                    return;
                }
            }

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

    /// <summary>The most recent changes, newest first. The id identifies the record, so it does not move when older
    /// records are dropped.</summary>
    public static List<Change> Changes(int take)
    {
        lock (Gate)
        {
            var table = Changes_();
            if (table is not null)
            {
                // A log that cannot be read shows as no history: the page still opens and the refresh button still
                // works. The reason is in the error log, and the file below is not consulted, because its records are
                // already in the table.
                try { return table.Value.Newest(take).Select(r => new Change(r.Id, r.At, r.What, r.Detail)).ToList(); }
                catch (Exception ex) { Smoke.Services.ErrorLog.WriteOnce("DiskLogRead", ex); return new List<Change>(); }
            }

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

    // The log table of this workspace, opened the first time the log is used and kept open: a second connection to the
    // workspace database is allowed, and the pages that read the log are opened again and again. Null means the stored
    // data of this workspace is being kept in files - either by choice or because its database would not open - and then
    // the log stays a file beside them, which is also what a rollback reads.
    private static Lazy<Storage.AppendTable>? _changes;

    private static Lazy<Storage.AppendTable>? Changes_()
    {
        if (KvStore.Shared is not Storage.KvSqliteStore) return null;
        _changes ??= new Lazy<Storage.AppendTable>(() =>
        {
            var table = new Storage.AppendTable(Storage.AppendTable.DatabaseFor(AppDir.Root), "disk_changes");
            ImportOldLog(table);
            return table;
        }, LazyThreadSafetyMode.None); // the caller holds Gate
        return _changes;
    }

    /// <summary>
    /// Brings the log of a workspace that stored it in <c>Disk\changes.jsonl</c> into the table, oldest first.
    /// The file is moved aside before anything is copied, so an interrupted import cannot add the same records twice;
    /// it is read from where it was moved to, and removed once the records are safely in the table. A file that was
    /// moved but never copied (the database was busy at that moment) is picked up again, but only while the table is
    /// still empty.
    /// </summary>
    private static void ImportOldLog(Storage.AppendTable table)
    {
        var source = File.Exists(ChangesPath) ? ChangesPath : null;
        if (source is null && table.Size().Count == 0 && File.Exists(ImportedPath)) source = ImportedPath;
        if (source is null) return;

        if (source == ChangesPath)
        {
            try
            {
                File.Move(ChangesPath, ImportedPath, overwrite: true);
                source = ImportedPath;
            }
            catch (Exception ex)
            {
                Smoke.Services.ErrorLog.WriteOnce("DiskLogImport", ex);
                return; // nothing was copied; the next start tries again
            }
        }

        try
        {
            var rows = new List<Storage.AppendTable.Row>();
            foreach (var line in File.ReadAllLines(source))
            {
                if (line.Trim().Length == 0) continue;
                try
                {
                    var c = JsonSerializer.Deserialize<Change>(line, Json);
                    if (c is not null) rows.Add(new Storage.AppendTable.Row(0, c.At, c.What, c.Detail));
                }
                catch (JsonException) { }
            }
            table.AddAll(rows);
            table.KeepNewest(MaxChanges);
            File.Delete(source); // the table is the log from here on; the file has no reader left
        }
        catch (Exception ex)
        {
            Smoke.Services.ErrorLog.WriteOnce("DiskLogImport", ex);
        }
    }
}
