using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;

namespace Smoke.Storage;

/// <summary>
/// A point-in-time copy of a workspace: its JSON files as they are on disk, plus a consistent copy of every SQLite
/// database taken with VACUUM INTO. Without that second part a copied .db is not a usable database: a database in WAL
/// mode keeps part of its latest writes in a side file, so a hand copy of the main file alone can lose the most recent
/// transactions, and copying while the app is writing can catch a half-written page.
/// </summary>
/// <remarks>
/// Snapshots are the only protection against a bad write or a bad migration reaching the copy of the data that is not
/// on GitHub (Hoster apps, Jira settings, automation history, netdata samples). They are kept outside the workspace
/// folder on purpose: deleting a workspace must not delete the copies that would let it be rebuilt.
/// </remarks>
public static class Snapshot
{
    /// <summary>What one snapshot run produced: where it went, and what it could not take.</summary>
    public sealed record Result(string Folder, List<string> Skipped, List<string> UnreadableDatabases);

    /// <summary>
    /// Where the snapshots of one workspace live: &lt;local base&gt;\backups\&lt;workspace id&gt;. Not inside the
    /// workspace folder, which a deleted workspace takes with it.
    /// </summary>
    public static string FolderFor(string localBase, string workspaceId) =>
        Path.Combine(localBase, "backups", workspaceId);

    /// <summary>The timestamp folder name of a snapshot, in UTC so a clock or daylight-saving change cannot reorder them.</summary>
    public static string Stamp() => DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);

    /// <summary>
    /// A snapshot folder while it is being filled. A folder with this suffix is not counted as a snapshot, so a run
    /// that was cancelled or crashed halfway leaves nothing that could be mistaken for a complete copy.
    /// </summary>
    private const string PartialSuffix = ".partial";

    /// <summary>When a database cannot be read: the reason, which is worth a line in the error log.</summary>
    public static IEnumerable<string> UnreadableDatabases(string dir)
    {
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.GetFiles(dir, "*.db", SearchOption.AllDirectories))
            if (Check(file) is { } reason)
                yield return Path.GetFileName(file) + ": " + reason;
    }

    /// <summary>
    /// Copies each labelled folder into a timestamped snapshot folder under <paramref name="parent"/>, then keeps the
    /// newest <paramref name="keep"/> snapshots and removes the rest. A file that cannot be read (locked by another
    /// process) is listed in the result instead of stopping the snapshot.
    /// </summary>
    /// <param name="skipDirs">
    /// Absolute folders to leave out entirely, matched on the path rather than on the folder name, so a folder a user
    /// happens to call the same thing is never skipped by accident. Used for the snapshot folder itself and for other
    /// workspaces that live inside this workspace's folder.
    /// </param>
    /// <param name="skipNames">
    /// Names of Smoke's own regenerable cache folders (thumbnails, published host output) at any depth. They are
    /// rebuilt from the real files, so copying them multiplies disk use and protects nothing. Matched on directory
    /// names only, never on a file name.
    /// </param>
    public static Result Take(string parent, IEnumerable<(string Label, string Dir)> folders, int keep,
        IEnumerable<string>? skipDirs = null, IEnumerable<string>? skipNames = null, CancellationToken cancel = default)
    {
        var stamp = Stamp();
        // The stamp is only second-precise, so two runs in the same second (a second instance, or a manual run next
        // to the scheduled one) need a different folder rather than writing over each other.
        var done = Path.Combine(parent, stamp);
        for (var attempt = 2; Directory.Exists(done); attempt++) done = Path.Combine(parent, $"{stamp}-{attempt}");
        var target = done + PartialSuffix;
        Directory.CreateDirectory(target);

        var skipped = new List<string>();
        var unreadable = new List<string>();
        var skip = (skipDirs ?? []).Select(Path.GetFullPath).ToList();
        var caches = (skipNames ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var (label, dir) in folders)
            {
                if (!Directory.Exists(dir)) continue;
                var into = Path.Combine(target, label);
                Directory.CreateDirectory(into);

                foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (IsSideFile(file)) continue; // the log files beside a database, folded in by VACUUM INTO
                    if (skip.Any(ancestor => IsUnder(file, ancestor))) continue;

                    var relative = Path.GetRelativePath(dir, file);
                    if (IsCacheFile(relative, caches)) continue;

                    var dest = Path.Combine(into, relative);
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        if (IsDatabase(file)) VacuumInto(file, dest, unreadable, label);
                        else File.Copy(file, dest, overwrite: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
                    {
                        skipped.Add(Path.Combine(label, relative));
                    }
                }
            }

            // The copy is only a snapshot once every file is in place.
            Directory.Move(target, done);
        }
        catch
        {
            Discard(target);
            throw;
        }

        Prune(parent, keep);
        return new Result(done, skipped, unreadable);
    }

    /// <summary>
    /// True when the database file can still be read. Run on a database at start-up: a file that fails this check has
    /// lost pages, and the app should say so rather than carry on writing into it.
    /// </summary>
    public static bool Readable(string databasePath) => Check(databasePath) is null;

    /// <summary>Why the database cannot be read, or null when it is fine.</summary>
    public static string? Check(string databasePath)
    {
        try
        {
            using var connection = Open(databasePath);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check";
            var answer = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            return string.Equals(answer, "ok", StringComparison.OrdinalIgnoreCase) ? null : answer;
        }
        catch (SqliteException ex) { return ex.Message; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
    }

    // A consistent copy of one database. When the source cannot be opened or is held by a writer, the database is
    // reported and left out of this snapshot: a half-copied or WAL-less .db looks like a backup and is neither.
    private static void VacuumInto(string source, string dest, List<string> unreadable, string label)
    {
        try
        {
            using var connection = Open(source);
            using var command = connection.CreateCommand();
            command.CommandText = "VACUUM INTO $dest";
            command.Parameters.AddWithValue("$dest", dest);
            command.ExecuteNonQuery();
        }
        catch (SqliteException ex)
        {
            unreadable.Add(Path.Combine(label, Path.GetFileName(source)) + ": " + ex.Message);
            try { if (File.Exists(dest)) File.Delete(dest); } catch (IOException) { }
        }
    }

    // Read-only, and willing to wait: another process may hold the write lock for a moment, and a snapshot that waits
    // a few seconds is worth more than one that skips the busiest database.
    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
        connection.Open();
        using var wait = connection.CreateCommand();
        wait.CommandText = "PRAGMA busy_timeout=10000;";
        wait.ExecuteNonQuery();
        return connection;
    }

    private static void Prune(string parent, int keep)
    {
        RemovePartials(parent); // a run that was cancelled or crashed before it finished
        if (keep < 1) return;
        try
        {
            // Only folders this class created (a timestamp name) are ever removed, so anything else the user keeps
            // next to the snapshots is never touched.
            var old = Directory.GetDirectories(parent)
                .Where(IsSnapshotFolder)
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                .Skip(keep)
                .ToList();
            foreach (var dir in old)
                try { Directory.Delete(dir, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // A snapshot folder is the timestamp, optionally with the -2, -3, ... suffix of a same-second second run.
    private static bool IsSnapshotFolder(string path)
    {
        var name = Path.GetFileName(path);
        var dash = name.LastIndexOf('-');
        if (dash > "yyyyMMdd-HHmmss".Length && int.TryParse(name[(dash + 1)..], out var attempt) && attempt > 1)
            name = name[..dash];
        return DateTime.TryParseExact(name, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    private static bool IsDatabase(string path) =>
        path.EndsWith(".db", StringComparison.OrdinalIgnoreCase);

    // The log files beside a database: -wal and -shm for a WAL database, -journal for the rollback-journal ones
    // (automation.db and netdata.db). A stale copy of any of them next to a good database makes SQLite undo part of
    // it on the next open, and VACUUM INTO already includes everything they hold.
    private static bool IsSideFile(string path) =>
        path.EndsWith("-wal", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("-shm", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("-journal", StringComparison.OrdinalIgnoreCase);

    private static void RemovePartials(string parent)
    {
        try
        {
            foreach (var dir in Directory.GetDirectories(parent, "*" + PartialSuffix)) Discard(dir);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void Discard(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // A file inside one of Smoke's regenerable cache folders. Only directory names count, so a user document that
    // happens to be called "Hosts" is still copied.
    private static bool IsCacheFile(string relative, HashSet<string> caches)
    {
        if (caches.Count == 0) return false;
        var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (var i = 0; i < parts.Length - 1; i++)
            if (caches.Contains(parts[i])) return true;
        return false;
    }

    private static bool IsUnder(string file, string ancestor)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(file));
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ancestor));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
