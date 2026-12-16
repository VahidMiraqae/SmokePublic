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
/// Snapshots are the only protection against a bad write or a bad migration reaching the one copy of the data that is
/// not on GitHub (Hoster apps, Jira settings, automation history, netdata samples).
/// </remarks>
public static class Snapshot
{
    /// <summary>What one snapshot run produced: where it went, and what it could not take.</summary>
    public sealed record Result(string Folder, List<string> Skipped, List<string> UnreadableDatabases);

    /// <summary>Where the snapshots of a workspace are kept.</summary>
    public static string FolderFor(string workspaceRoot) => Path.Combine(workspaceRoot, "backups");

    /// <summary>
    /// Copies each labelled folder into a timestamped snapshot folder under <paramref name="parent"/>, then keeps the
    /// newest <paramref name="keep"/> snapshots and removes the rest. A file that cannot be read (locked by another
    /// process) is listed in the result instead of stopping the snapshot.
    /// </summary>
    public static Result Take(string parent, IEnumerable<(string Label, string Dir)> folders, int keep)
    {
        var target = Path.Combine(parent, DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(target);

        var skipped = new List<string>();
        var unreadable = new List<string>();

        foreach (var (label, dir) in folders)
        {
            if (!Directory.Exists(dir)) continue;
            var into = Path.Combine(target, label);
            Directory.CreateDirectory(into);

            foreach (var file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                if (IsWalSideFile(file)) continue; // VACUUM INTO folds these into the database copy itself
                var dest = Path.Combine(into, Path.GetRelativePath(dir, file));
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    if (IsDatabase(file)) VacuumInto(file, dest, unreadable, label);
                    else File.Copy(file, dest, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SqliteException)
                {
                    skipped.Add(Path.Combine(label, Path.GetRelativePath(dir, file)));
                }
            }
        }

        Prune(parent, keep);
        return new Result(target, skipped, unreadable);
    }

    /// <summary>
    /// True when the database file can still be read. Run on a database at start-up: a file that fails this check has
    /// lost pages, and the app should say so rather than carry on writing into it.
    /// </summary>
    public static bool Readable(string databasePath)
    {
        try
        {
            using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check";
            return string.Equals(Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture), "ok", StringComparison.OrdinalIgnoreCase);
        }
        catch (SqliteException) { return false; }
    }

    // A consistent copy of one database. When the source cannot be opened, the attempt is recorded and the snapshot
    // carries on with the other files: one damaged database must not cost the user a snapshot of everything else.
    private static void VacuumInto(string source, string dest, List<string> unreadable, string label)
    {
        try
        {
            using var connection = new SqliteConnection($"Data Source={source};Mode=ReadOnly");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "VACUUM INTO $dest";
            command.Parameters.AddWithValue("$dest", dest);
            command.ExecuteNonQuery();
        }
        catch (SqliteException)
        {
            unreadable.Add(Path.Combine(label, Path.GetFileName(source)));
            try { File.Copy(source, dest, overwrite: true); } catch (IOException) { }
        }
    }

    private static void Prune(string parent, int keep)
    {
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
                try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
        catch (IOException) { }
    }

    private static bool IsSnapshotFolder(string path) =>
        DateTime.TryParseExact(Path.GetFileName(path), "yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static bool IsDatabase(string path) =>
        path.EndsWith(".db", StringComparison.OrdinalIgnoreCase);

    private static bool IsWalSideFile(string path) =>
        path.EndsWith("-wal", StringComparison.OrdinalIgnoreCase) || path.EndsWith("-shm", StringComparison.OrdinalIgnoreCase);
}
