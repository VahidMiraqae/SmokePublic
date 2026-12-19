using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Smoke.Storage;

namespace Smoke.Services;

/// <summary>
/// Records background failures, so a failure that was safe to skip is not silently lost. They are kept as rows of the
/// <c>error_log</c> table in the workspace database, newest kept and oldest dropped, and read back newest first.
/// </summary>
/// <remarks>
/// The rows were a file (<c>error.log</c>) that rotated the whole history away: past a megabyte it was moved to
/// <c>error.log.old</c> and started again, so the failure that happened an hour ago was gone in one step, and nothing
/// read the file anyway. In the table the same rows are bounded by count instead of by size, they survive the copy Smoke
/// makes of the workspace, and they can be listed with their time and source.
///
/// The file path stays as the fallback: this is the thing that reports a broken workspace database, so it cannot depend
/// on that database being open. Anything going wrong on the way to the table - and there is no recursion to run into,
/// because nothing here opens the shared key/value store - falls back to appending to <c>error.log</c> as before.
/// </remarks>
public static class ErrorLog
{
    private const long MaxBytes = 1024 * 1024;
    private const int KeepRows = 5000;
    private static readonly ConcurrentDictionary<string, string> LastMessage = new();
    private static readonly object Gate = new();

    private static AppendTable? _table;
    private static bool _tableFailed;
    private static bool _fileOnly;
    private static string? _rootOverride; // set by a test; the workspace root is otherwise read when it is needed

    /// <summary>The name of the table, for a reader that wants to query it directly.</summary>
    public const string TableName = "error_log";

    /// <summary>
    /// Like <see cref="Write"/>, but writes only when the message differs from the last one written for the same source.
    /// For failures that repeat on every timer tick.
    /// </summary>
    public static void WriteOnce(string source, Exception ex)
    {
        if (LastMessage.TryGetValue(source, out var last) && last == ex.Message) return;
        LastMessage[source] = ex.Message;
        Write(source, ex);
    }

    public static void Write(string source, Exception ex) => Write(source, ex.ToString());

    /// <summary>For a failure worth recording that is not an exception - a snapshot that could not read some files.</summary>
    public static void Write(string source, string message)
    {
        try
        {
            // Inside the try on purpose: the data root is read from the workspace registry, and a logging call must
            // never fail because of the thing it is reporting on.
            var at = DateTime.Now;
            var table = Table();
            if (table is not null)
            {
                try
                {
                    table.Add(at, source, message);
                    table.KeepNewest(KeepRows);
                    return;
                }
                catch { _table?.Dispose(); _table = null; } // the database is not usable; the file below is the fallback
            }

            if (FilePath is not { } path) return; // the workspace itself is what is broken; nothing to append to
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Append(path, $"{at:O}: {source}: {message}\n");
        }
        catch
        {
            // Logging is best effort.
        }
    }

    /// <summary>The recorded failures, newest first.</summary>
    public static List<Entry> Read(int take)
    {
        lock (Gate)
        {
            try
            {
                var table = Table();
                if (table is not null)
                {
                    return table.Newest(take)
                        .Select(r => new Entry(r.Id, r.At, r.What, r.Detail))
                        .ToList();
                }
                return ReadFile(take);
            }
            catch { return new List<Entry>(); } // reading the log must not fail either
        }
    }

    /// <summary>One recorded failure.</summary>
    public sealed record Entry(long Id, DateTime At, string Source, string Message);

    // The workspace's error table, opened the first time something is logged and kept open. Null when this workspace
    // keeps its stored data in files, in which case the log stays a file too; the check is tried again until it holds,
    // because the very first failure of a new workspace can arrive before its database has been created. Once the
    // database is there but will not open, the file path is used for the rest of the session.
    private static AppendTable? Table()
    {
        lock (Gate)
        {
            if (_table is not null) return _table;
            if (_tableFailed || _fileOnly) return null;

            var root = Root;
            if (root is null || !KvStores.UseSqlite || !File.Exists(AppendTable.DatabaseFor(root))) return null;

            try
            {
                _table = new AppendTable(AppendTable.DatabaseFor(root), TableName);
                ImportOldFile(_table);
                return _table;
            }
            catch
            {
                _tableFailed = true;
                _table = null;
                return null; // the reason is not worth a line here: this is the error log itself
            }
        }
    }

    // A workspace root, read once so a logging call cannot be brought down by the workspace registry.
    private static string? Root
    {
        get
        {
            if (_rootOverride is not null) return _rootOverride;
            try { return Smoke.Data.AppDir.Root; }
            catch { return null; }
        }
    }

    /// <summary>
    /// Brings the rows of a workspace that kept its failures in <c>error.log</c> into the table, oldest first, and moves
    /// the file aside before anything is copied so an interrupted import cannot add them twice. The line format is the
    /// one that was written: the time, the source and the message, the message allowed to contain colons.
    /// </summary>
    private static void ImportOldFile(AppendTable table)
    {
        var path = FilePath;
        if (path is null) return;
        var kept = path + ImportSuffix;
        string? source;
        try
        {
            source = File.Exists(path) ? path : null;
            if (source is null && table.Size().Count == 0 && File.Exists(kept)) source = kept;
            if (source is null) return;

            if (source == path)
            {
                File.Move(path, kept, overwrite: true);
                source = kept;
            }
        }
        catch { return; } // nothing was copied; the next start tries again

        try
        {
            var rows = new List<AppendTable.Row>();
            foreach (var line in File.ReadAllLines(source!))
            {
                var match = Line.Match(line);
                if (!match.Success)
                {
                    rows.Add(new AppendTable.Row(0, DateTime.Now, "error.log", line)); // a line of another shape is kept whole
                    continue;
                }
                var at = DateTime.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var parsed) ? parsed : DateTime.Now;
                rows.Add(new AppendTable.Row(0, at, match.Groups[2].Value, match.Groups[3].Value));
            }
            table.AddAll(rows);
            table.KeepNewest(KeepRows);
            File.Delete(source!); // the table is the log from here on; the file has no reader left
        }
        catch { } // the file stays where it is, and the next start tries again
    }

    // The file this log falls back to, null when the workspace folder itself cannot be found.
    private static string? FilePath => Root is { } root ? Path.Combine(root, "error.log") : null;

    private static readonly Regex Line = new(
        @"^(?<at>\d{4}-\d{2}-\d{2}T[0-9:.+\-]+): (?<source>[^:]+): (?<message>.*)$", RegexOptions.Compiled);

    private static List<Entry> ReadFile(int take)
    {
        if (FilePath is not { } path || !File.Exists(path)) return new List<Entry>();
        var lines = File.ReadAllLines(path);
        var found = new List<Entry>();
        for (var i = lines.Length - 1; i >= 0 && found.Count < take; i--)
        {
            var match = Line.Match(lines[i]);
            if (!match.Success) { found.Add(new Entry(found.Count + 1, DateTime.Now, "error.log", lines[i])); continue; }
            var at = DateTime.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var parsed) ? parsed : DateTime.Now;
            found.Add(new Entry(found.Count + 1, at, match.Groups[2].Value, match.Groups[3].Value));
        }
        return found;
    }

    // Appends, rotating the previous file aside once it is large enough to be worth reading from the end.
    private static void Append(string path, string line)
    {
        if (File.Exists(path) && new FileInfo(path).Length > MaxBytes) File.Move(path, path + ".old", overwrite: true);
        File.AppendAllText(path, line);
    }

    /// <summary>
    /// Keeps this session's failures in <c>error.log</c> instead of the workspace database. Called before a snapshot is
    /// restored: the restore renames the workspace folders aside, and a database opened in one of them at that moment
    /// holds the folder the restore has to move. The file is read into the table by the next start.
    /// </summary>
    public static void PreferFile()
    {
        lock (Gate)
        {
            _table?.Dispose();
            _table = null;
            _fileOnly = true;
        }
    }

    private const string ImportSuffix = ".imported";

    /// <summary>
    /// Lets this session use the workspace database again, after <see cref="PreferFile"/>. Called once the restore is
    /// over: the folders on disk are now the ones the session will keep open, and the file written during the restore is
    /// read into the table by the next write.
    /// </summary>
    public static void ResumeTable()
    {
        lock (Gate)
        {
            _fileOnly = false;
            _tableFailed = false; // the database the restore replaced is a different one from the one that failed
        }
    }

    /// <summary>Closes the table connection, so nothing holds the workspace folder while the process is still alive.</summary>
    public static void Close()
    {
        lock (Gate)
        {
            _table?.Dispose();
            _table = null;
        }
    }

    /// <summary>Points the log at another workspace folder. Only Smoke's own tests call this.</summary>
    internal static void UseWorkspaceForTests(string? root)
    {
        lock (Gate)
        {
            _table?.Dispose();
            _table = null;
            _tableFailed = false;
            _fileOnly = false;
            _rootOverride = root;
        }
    }
}
