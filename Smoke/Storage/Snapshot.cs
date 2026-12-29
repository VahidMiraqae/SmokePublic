using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Smoke.Data;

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

    /// <summary>
    /// When a database cannot be read: the reason, which is worth a line in the error log. Folders the snapshot does
    /// not copy (browser profiles, regenerable caches, the backups and other workspaces) are not checked either - a
    /// program's own working files being locked is not damage to Smoke's data.
    /// </summary>
    public static IEnumerable<string> UnreadableDatabases(string dir, IEnumerable<string>? skipDirs = null,
        IEnumerable<string>? skipNames = null)
    {
        if (!Directory.Exists(dir)) yield break;
        var skip = (skipDirs ?? []).Select(Path.GetFullPath).ToList();
        var caches = (skipNames ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.GetFiles(dir, "*.db", SearchOption.AllDirectories))
        {
            if (skip.Any(ancestor => IsUnder(file, ancestor))) continue;
            if (IsCacheFile(Path.GetRelativePath(dir, file), caches)) continue;
            if (Check(file) is { } reason)
                yield return Path.GetFileName(file) + ": " + reason;
        }
    }

    /// <summary>Where the record of the last snapshot run lives, and where "when did it last run" is read from.</summary>
    public static string MarkerPath(string parent) => Path.Combine(parent, "last.json");

    /// <summary>
    /// Records that a snapshot completed, so the schedule can be measured from real completions rather than from when
    /// the process happened to start, and so the app can tell the user what it has. How big each copy is comes from
    /// <see cref="Copies"/>, which looks at the folders themselves rather than at what the run remembered.
    /// </summary>
    public static void WriteMarker(string parent, string folder, int unreadableDatabases, int unreadableFiles) =>
        JsonFile.WriteAtomic(MarkerPath(parent), JsonSerializer.Serialize(new
        {
            takenAtUtc = DateTime.UtcNow,
            folder,
            unreadableDatabases,
            unreadableFiles,
        }));

    /// <summary>When the last snapshot completed, or null when there has never been one.</summary>
    public static DateTime? LastRunUtc(string parent)
    {
        if (LastRun(parent) is { } record && record.TryGetProperty("takenAtUtc", out var taken) && taken.TryGetDateTime(out var utc))
            return utc;
        // The first version of this schedule remembered the run in a plain text file; honour it so an upgrade does
        // not take a fresh copy straight away.
        try
        {
            var legacy = Path.Combine(parent, "last.txt");
            if (File.Exists(legacy) && DateTime.TryParse(File.ReadAllText(legacy), CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var written)) return written;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>The record of the last completed snapshot, or null when there has never been one.</summary>
    public static JsonElement? LastRun(string parent)
    {
        try
        {
            if (!File.Exists(MarkerPath(parent))) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(MarkerPath(parent)));
            return doc.RootElement.Clone();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Where a snapshot attempt that produced nothing leaves its reason. Without it a failing run is invisible: the copy
    /// folders are written only by a run that got somewhere, so the Backup page keeps showing the last good copy - or
    /// "no copy has been made yet" - while the attempt that failed every half hour sits only in the error log, which no
    /// page reads. It is a file like the success marker, so an attempt that failed at startup is still remembered after
    /// a restart, and it is cleared by the next attempt that produces a copy.
    /// </summary>
    public static string FailurePath(string parent) => Path.Combine(parent, "failed.json");

    /// <summary>Records why a snapshot attempt produced no copy, and cleans up the half-filled folder it left behind.</summary>
    public static void WriteFailure(string parent, string reason) => WriteFailure(parent, reason, null);

    public static void WriteFailure(string parent, string reason, Exception? error)
    {
        JsonFile.WriteAtomic(FailurePath(parent), JsonSerializer.Serialize(new
        {
            failedAtUtc = DateTime.UtcNow,
            reason,
            error = error is null ? null : error.GetType().Name + ": " + error.Message,
        }));
        RemovePartials(parent); // the attempt is over; nothing of it belongs beside the copies
    }

    /// <summary>The last snapshot attempt that produced no copy, or null when the newest attempt finished.</summary>
    public static JsonElement? LastFailure(string parent) => Read(FailurePath(parent));

    /// <summary>Forgets a failed attempt, because a later one produced a copy.</summary>
    public static void ClearFailure(string parent)
    {
        try { File.Delete(FailurePath(parent)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>One snapshot on disk: its folder, when it was taken, how much it holds, and what it could not read.</summary>
    public sealed record Copy(string Folder, DateTime TakenAt, long Bytes, int Files, int UnreadableFiles, int UnreadableDatabases);

    /// <summary>The notes a completed snapshot writes about itself.</summary>
    private const string InfoName = "info.json";

    /// <summary>The snapshots this workspace already has, newest first.</summary>
    public static List<Copy> Copies(string parent)
    {
        var found = new List<Copy>();
        try
        {
            foreach (var dir in Directory.GetDirectories(parent))
            {
                if (!TryStamp(Path.GetFileName(dir), out var takenAt)) continue;
                // Read what the run recorded rather than walking a full copy of the workspace on the request thread.
                if (Read(Path.Combine(dir, InfoName)) is { } info)
                {
                    found.Add(new Copy(dir, takenAt, Get(info, "bytes"), (int)Get(info, "files"),
                        (int)Get(info, "unreadableFiles"), (int)Get(info, "unreadableDatabases")));
                    continue;
                }
                var (bytes, files) = Measure(dir);
                found.Add(new Copy(dir, takenAt, bytes, files, 0, 0));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return found.OrderByDescending(c => c.TakenAt).ToList();
    }

    private static (long Bytes, int Files) Measure(string folder)
    {
        long bytes = 0;
        int files = 0;
        try
        {
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                try { bytes += new FileInfo(file).Length; files++; } catch (IOException) { }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return (bytes, files);
    }

    // What the run knew about this copy: written last, so a snapshot folder without it was never completed.
    private static void WriteInfo(string folder, List<string> skipped, List<string> unreadable)
    {
        var (bytes, files) = Measure(folder);
        JsonFile.WriteAtomic(Path.Combine(folder, InfoName), JsonSerializer.Serialize(new
        {
            takenAtUtc = DateTime.UtcNow,
            bytes,
            files,
            unreadableFiles = skipped.Count,
            unreadableDatabases = unreadable.Count,
        }));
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
        // A run that was killed leaves its .partial folder behind; starting from that would let an unfinished copy be
        // renamed as if it were a complete one.
        Discard(target);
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
            WriteInfo(done, skipped, unreadable);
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
    /// True when a file that <see cref="Take"/> would copy was written after <paramref name="utc"/>. The side files of a
    /// database count only while they hold something: merely reading a database creates them empty.
    /// </summary>
    public static bool ChangedSince(DateTime utc, IEnumerable<string> dirs, IEnumerable<string>? skipDirs = null,
        IEnumerable<string>? skipNames = null)
    {
        var skip = (skipDirs ?? []).Select(Path.GetFullPath).ToList();
        var caches = (skipNames ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var dir in dirs.Where(Directory.Exists))
                foreach (var file in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    if (file.LastWriteTimeUtc <= utc) continue;
                    if (file.Name.EndsWith("-shm", StringComparison.OrdinalIgnoreCase)) continue;
                    if (IsSideFile(file.Name) && file.Length == 0) continue;
                    if (skip.Any(ancestor => IsUnder(file.FullName, ancestor))) continue;
                    if (!IsCacheFile(Path.GetRelativePath(dir, file.FullName), caches)) return true;
                }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; } // unknown: a copy too many is the safe side
    }

    /// <summary>Where a restore put the data it replaced. Null for a root that did not exist to be replaced.</summary>
    public sealed record RestoreResult(string CopyFolder, string? LocalAside, string? RoamingAside);

    /// <summary>
    /// Replaces the live roots of a workspace with one of the copies <see cref="Take"/> made. What is there now is
    /// renamed aside rather than deleted, so the user can still read the data the restore overwrote, and a restore that
    /// fails partway puts those folders back and leaves the workspace as it was.
    /// </summary>
    /// <remarks>
    /// Only safe while nothing has the workspace open: the databases a restore replaces are the files a running Smoke
    /// keeps open, which is why App.xaml.cs calls this before any store starts. A copy's .db files are the result of
    /// VACUUM INTO, already complete and consistent, so they arrive as plain files with no -wal or -shm beside them.
    /// A run that never got as far as copying anything back is repaired by <see cref="RecoverInterruptedRestores"/>.
    /// </remarks>
    public static RestoreResult Restore(string copyFolder, string localRoot, string roamingRoot)
    {
        var copy = Path.GetFullPath(copyFolder);
        // A .partial folder is a run that never finished: it is missing files, and treating it as a copy would replace
        // good data with a half one. info.json is written last, so its absence says the same thing.
        if (Path.GetFileName(copy).EndsWith(PartialSuffix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("That copy was never finished, so Smoke will not restore from it.");
        if (!Directory.Exists(copy))
            throw new InvalidOperationException("That copy is not on this PC: " + copy);
        if (!File.Exists(Path.Combine(copy, InfoName)))
            throw new InvalidOperationException("That folder is not a copy Smoke completed - it has no " + InfoName + ".");

        var stamp = Stamp();
        var moved = new List<(string Original, string Aside)>();
        try
        {
            var localAside = MoveAside(localRoot, moved, stamp);
            var roamingAside = MoveAside(roamingRoot, moved, stamp);

            // The Default workspace's local root is the folder that holds every workspace's copies, so moving it aside
            // moved the copy being restored too. Look for it where it actually is now.
            var source = Rehome(copy, moved);
            CopyInto(Path.Combine(source, "local"), localRoot, stamp);
            CopyInto(Path.Combine(source, "roaming"), roamingRoot, stamp);

            KeepCopiesWhereTheyWere(moved);
            return new RestoreResult(copy, localAside, roamingAside);
        }
        catch (Exception ex)
        {
            // The reason the restore failed travels with the rollback, so the log says both.
            if (Rollback(moved) is { } stranded) throw new InvalidOperationException(stranded, ex);
            throw;
        }
    }

    /// <summary>
    /// Puts back the data of a restore that never finished. A restore renames the live root aside before the copy is
    /// written back into it, so a process killed or a PC losing power between those two steps leaves the workspace
    /// folder missing and its real data sitting in a &lt;root&gt;.before-restore-* folder next to it: the next start
    /// comes up looking like an empty workspace and nothing puts the data back.
    /// </summary>
    /// <remarks>
    /// Only a missing live root triggers this - a workspace that is there wins, and its aside folders stay where they
    /// are as the history of earlier restores. The newest aside folder is the one that held the workspace at the time
    /// of the interrupted restore; older ones are left untouched. Nothing is ever deleted, and a folder that cannot be
    /// renamed back is reported in the result instead of thrown: a start that cannot repair the workspace must still run.
    /// </remarks>
    public static List<string> RecoverInterruptedRestores(string root)
    {
        var repaired = new List<string>();
        var original = Path.GetFullPath(root);
        try
        {
            if (Directory.Exists(original)) return repaired;
            if (AsideFolders(original) is not { Count: > 0 } aside) return repaired; // nothing was ever moved aside

            // Newest first: the stamp in the name sorts by time, and the -2, -3 suffix of a same-stamp later run sorts
            // after the plain name it was given next to.
            Directory.Move(aside[0], original);
            repaired.Add($"{Path.GetFileName(original)} was missing; the data an interrupted restore left in " +
                         $"{Path.GetFileName(aside[0])} was put back in its place." +
                         (aside.Count > 1 ? $" The older {aside.Count - 1} aside folders were left as they are." : ""));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Better to say where the data is than to lose it, or to stop the app from starting at all.
            repaired.Add($"{Path.GetFileName(original)}: an interrupted restore could not be undone - {ex.Message}");
        }
        return repaired;
    }

    // The aside folders <see cref="MoveAside"/> left next to a live root, newest first.
    private static List<string> AsideFolders(string original)
    {
        var parent = Path.GetDirectoryName(original);
        if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return [];
        var marker = Path.GetFileName(original) + ".before-restore-";
        return Directory.GetDirectories(parent)
            .Where(dir => Path.GetFileName(dir).StartsWith(marker, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(dir => Path.GetFileName(dir), StringComparer.Ordinal)
            .ToList();
    }

    // Renames one live root out of the way and remembers the pair so it can be undone. A root that does not exist yet
    // (a workspace that has never written there) has nothing to keep.
    private static string? MoveAside(string root, List<(string Original, string Aside)> moved, string stamp)
    {
        var original = Path.GetFullPath(root);
        if (!Directory.Exists(original)) return null;
        var aside = $"{original}.before-restore-{stamp}";
        for (var attempt = 2; Directory.Exists(aside); attempt++) aside = $"{original}.before-restore-{stamp}-{attempt}";
        Directory.Move(original, aside);
        moved.Add((original, aside));
        return aside;
    }

    // Where the copy folder is after the roots were renamed: for the Default workspace it sits inside its own local
    // root, so it travelled into the aside folder with it.
    private static string Rehome(string copy, List<(string Original, string Aside)> moved)
    {
        foreach (var (original, aside) in moved)
            if (IsUnder(copy, original))
                return Path.Combine(aside, Path.GetRelativePath(original, copy));
        return copy;
    }

    /// <summary>
    /// One labelled folder of the copy, into the live root it was taken from. Missing parents are created: the live root
    /// was renamed aside, so it starts empty. The files go into a sibling staging folder and only the completed folder
    /// is renamed onto the live path, so the live root either holds the whole copy or does not exist at all: copying
    /// straight into it would leave a root that exists but is half-populated when the process is killed halfway, and
    /// <see cref="RecoverInterruptedRestores"/> deliberately ignores a root that exists, so the half workspace would be
    /// taken as the real one. A failed attempt leaves the live root missing, which the next start repairs from the
    /// aside folder.
    /// </summary>
    private static void CopyInto(string from, string to, string stamp)
    {
        var live = Path.GetFullPath(to);
        var staging = $"{live}.restoring-{stamp}";
        for (var attempt = 2; Directory.Exists(staging); attempt++) staging = $"{live}.restoring-{stamp}-{attempt}";
        try
        {
            Directory.CreateDirectory(staging);
            if (Directory.Exists(from)) // the root did not exist when this copy was taken
                foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    if (IsSideFile(file)) continue; // a copy holds none, and a stale one beside a restored .db would undo it
                    var dest = Path.Combine(staging, Path.GetRelativePath(from, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    File.Copy(file, dest, overwrite: true);
                }

            // The workspace folder always exists after a restore, even when the copy held nothing for that root: a missing
            // folder would look to the next start like a restore that was cut off, and it would move the old data back and
            // undo the restore the user asked for.
            Directory.Move(staging, live);
        }
        catch
        {
            // Nothing half-written may sit where the workspace belongs: with the live root missing instead, the next
            // start puts back the data this restore renamed aside.
            Discard(staging);
            throw;
        }
    }

    /// <summary>
    /// What belongs to this PC rather than to one workspace, and therefore sits inside the Default workspace's local
    /// root: the folder holding every other workspace's data, and the two files that say which workspaces this PC has
    /// and that the old-name migration has already run. The copies of every workspace live in the backups folder, which
    /// is why deleting a workspace cannot delete them. A copy leaves the folders out and carries an older version of the
    /// files, so a restore must never let the copy decide what this PC has.
    /// </summary>
    private static readonly string[] PerPcFolders = ["backups", "workspaces"];

    private static readonly string[] PerPcFiles = ["workspaces.json", "migration.json"];

    /// <summary>
    /// Puts back the parts of a moved root that describe this PC rather than the workspace being restored - see
    /// <see cref="PerPcFolders"/>. Only the Default workspace's local root contains them; for any other workspace the
    /// existence checks simply find nothing. Nothing is deleted and nothing is silently overwritten: when the copy
    /// itself wrote a folder of the same name, the restore is refused and the rollback leaves the workspace as it was.
    /// A move that the disk refuses (a folder held open) leaves that part inside the aside folder the result names.
    /// </summary>
    private static void KeepCopiesWhereTheyWere(List<(string Original, string Aside)> moved)
    {
        // Decided before anything is moved: a refusal partway would leave part of this PC's data in a live root that
        // the rollback is about to delete.
        var putBack = new List<(string From, string To, bool FromTheCopy)>();
        foreach (var (original, aside) in moved)
        {
            foreach (var name in PerPcFolders)
            {
                if (!Directory.Exists(Path.Combine(aside, name))) continue;
                if (Directory.Exists(Path.Combine(original, name)))
                    throw new InvalidOperationException(
                        $"The copy holds its own {name} folder, so the one this PC had in {aside} could not be put " +
                        "back without overwriting it. Nothing was changed.");
                putBack.Add((Path.Combine(aside, name), Path.Combine(original, name), FromTheCopy: false));
            }

            foreach (var name in PerPcFiles)
            {
                if (!File.Exists(Path.Combine(aside, name))) continue;
                // What stands at the live path now is the older version the copy just wrote, and the copy still holds
                // it, so this PC's current version wins and nothing is lost by moving it in.
                putBack.Add((Path.Combine(aside, name), Path.Combine(original, name), FromTheCopy: true));
            }
        }

        foreach (var (from, to, fromTheCopy) in putBack)
            try
            {
                if (fromTheCopy) File.Move(from, to, overwrite: true);
                else Directory.Move(from, to);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
    }

    /// <summary>
    /// Puts every aside folder back where it was, so a failed restore leaves the workspace with its data in place. A
    /// half-written live root (one a copy step got as far as writing) goes first: it only holds what this attempt
    /// copied. Returns where data had to be left when a folder could not be put back, or null when everything went back.
    /// </summary>
    private static string? Rollback(List<(string Original, string Aside)> moved)
    {
        string? stranded = null;
        for (var i = moved.Count - 1; i >= 0; i--)
        {
            var (original, aside) = moved[i];
            try
            {
                Discard(original);
                Directory.Move(aside, original);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Better to say where the data is than to lose it, or to hide the failure that brought us here.
                stranded ??= $"{ex.Message} The restored copy is incomplete and the data it replaced is still in {aside}.";
            }
        }
        return stranded;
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
        catch (SqliteException ex)
        {
            // BUSY (5) and LOCKED (6) mean somebody else holds the file, not that it lost pages - say which it is.
            return ex.SqliteErrorCode is 5 or 6 ? "in use by another program, not checked: " + ex.Message : ex.Message;
        }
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
        // No pooling: a pooled connection keeps the file open after Dispose, and Smoke later moves or deletes these
        // folders (a restore puts the workspace aside, deleting a workspace removes it) - a lingering handle turns that
        // into a sharing violation.
        var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=false");
        connection.Open();
        using var wait = connection.CreateCommand();
        wait.CommandText = "PRAGMA busy_timeout=10000;";
        wait.ExecuteNonQuery();
        return connection;
    }

    private static void Prune(string parent, int keep)
    {
        RemovePartials(parent); // a run that was cancelled or crashed before it finished
        try { File.Delete(Path.Combine(parent, "last.txt")); } catch (IOException) { } catch (UnauthorizedAccessException) { } // replaced by last.json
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
    private static bool IsSnapshotFolder(string path) => TryStamp(Path.GetFileName(path), out _);

    private static bool TryStamp(string name, out DateTime takenAt)
    {
        var dash = name.LastIndexOf('-');
        if (dash > "yyyyMMdd-HHmmss".Length && int.TryParse(name[(dash + 1)..], out var attempt) && attempt > 1)
            name = name[..dash];
        return DateTime.TryParseExact(name, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out takenAt);
    }

    private static long Get(JsonElement info, string name) =>
        info.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;

    private static JsonElement? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.Clone();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsDatabase(string path) =>
        path.EndsWith(".db", StringComparison.OrdinalIgnoreCase);

    // The log files beside a database: -wal and -shm for a WAL database, -journal for the rollback-journal ones
    // (automation.db, and netdata.db in a workspace that still keeps its stored data in files). A stale copy of any of
    // them next to a good database makes SQLite undo part of
    // it on the next open, and VACUUM INTO already includes everything they hold.
    private static bool IsSideFile(string path) =>
        path.EndsWith("-wal", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("-shm", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith("-journal", StringComparison.OrdinalIgnoreCase);

    internal static void RemovePartials(string parent)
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

    // Used for the folders a snapshot leaves out, and for checking that a restore was asked for inside the workspace's
    // own copies rather than at an arbitrary path. Paths are compared resolved, and case-insensitively as Windows does.
    internal static bool IsUnder(string file, string ancestor)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(file));
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(ancestor));
        return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
