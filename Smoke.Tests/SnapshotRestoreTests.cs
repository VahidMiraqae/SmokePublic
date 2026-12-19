using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// Bringing a workspace copy back. Two things have to hold: the copy really lands on the workspace, including its
/// databases, and the data it replaced is still on the disk afterwards - a restore that can fail silently is worse
/// than no restore at all.
/// </summary>
public class SnapshotRestoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-restore-" + Guid.NewGuid().ToString("N"));
    private readonly string _local;
    private readonly string _roaming;
    private readonly string _backups;

    public SnapshotRestoreTests()
    {
        _local = Path.Combine(_root, "Smoke", "local");
        _roaming = Path.Combine(_root, "Smoke-roaming");
        _backups = Path.Combine(_root, "Smoke", "backups", "ws1");
        Directory.CreateDirectory(_local);
        Directory.CreateDirectory(_roaming);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static void Put(string dir, string name, string content) =>
        File.WriteAllText(Path.Combine(dir, name), content);

    /// <summary>A WAL database in <paramref name="dir"/>, with <paramref name="rows"/> rows added each call.</summary>
    private static void AddRows(string dir, string name, int rows)
    {
        using var connection = new SqliteConnection($"Data Source={Path.Combine(dir, name)}");
        connection.Open();
        using var setup = connection.CreateCommand();
        setup.CommandText = "PRAGMA journal_mode=WAL; CREATE TABLE IF NOT EXISTS t (id INTEGER PRIMARY KEY, body TEXT);";
        setup.ExecuteNonQuery();
        for (var i = 0; i < rows; i++)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO t (body) VALUES ($body)";
            insert.Parameters.AddWithValue("$body", "row-" + Guid.NewGuid().ToString("N"));
            insert.ExecuteNonQuery();
        }
        // The point of the test is what the copy holds, so the side file has to be folded in as the app does.
        using var checkpoint = connection.CreateCommand();
        checkpoint.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        checkpoint.ExecuteNonQuery();
    }

    private static int Rows(string database)
    {
        using var connection = new SqliteConnection($"Data Source={database};Mode=ReadOnly");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM t";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private string Take() =>
        Snapshot.Take(_backups, new[] { ("local", _local), ("roaming", _roaming) }, keep: 5).Folder;

    [Fact]
    public void A_copy_goes_back_over_the_workspace_and_what_it_replaced_stays_on_disk()
    {
        Put(_local, "smoke.timers.json", "[1]");
        AddRows(_local, "smoke.db", 2);
        Put(_roaming, "jira.json", "{\"host\":\"a\"}");

        var copy = Take();

        // The workspace moves on after the copy was taken.
        Put(_local, "smoke.timers.json", "[1,2,3]");
        Put(_local, "added-later.json", "[]");
        AddRows(_local, "smoke.db", 3);
        Put(_roaming, "jira.json", "{\"host\":\"b\"}");

        // A pooled connection keeps its file open, which is exactly what a restore cannot tolerate: it moves the
        // folder the database lives in.
        SqliteConnection.ClearAllPools();

        var result = Snapshot.Restore(copy, _local, _roaming);

        Assert.Equal("[1]", File.ReadAllText(Path.Combine(_local, "smoke.timers.json")));
        Assert.False(File.Exists(Path.Combine(_local, "added-later.json")));
        Assert.Equal(2, Rows(Path.Combine(_local, "smoke.db")));
        Assert.Equal("{\"host\":\"a\"}", File.ReadAllText(Path.Combine(_roaming, "jira.json")));

        // What was replaced is kept, not deleted, and named to the caller.
        Assert.NotNull(result.LocalAside);
        Assert.NotNull(result.RoamingAside);
        Assert.Equal("[1,2,3]", File.ReadAllText(Path.Combine(result.LocalAside!, "smoke.timers.json")));
        Assert.Equal(5, Rows(Path.Combine(result.LocalAside!, "smoke.db")));
    }

    [Fact]
    public void A_folder_that_is_not_a_finished_copy_is_refused_and_touches_nothing()
    {
        Put(_local, "smoke.timers.json", "[1]");
        var copy = Take();
        Put(_local, "smoke.timers.json", "[2]");

        // A run that was cancelled halfway: it can hold files and even info.json, and is still not a copy.
        var partial = copy + ".partial";
        Directory.CreateDirectory(partial);
        File.Copy(Path.Combine(copy, "info.json"), Path.Combine(partial, "info.json"));
        Assert.Throws<InvalidOperationException>(() => Snapshot.Restore(partial, _local, _roaming));

        // A folder with a copy's name and nothing in it.
        var bare = Path.Combine(_backups, "20260101-000000");
        Directory.CreateDirectory(bare);
        Assert.Throws<InvalidOperationException>(() => Snapshot.Restore(bare, _local, _roaming));

        // A copy that is gone.
        Assert.Throws<InvalidOperationException>(() => Snapshot.Restore(Path.Combine(_backups, "20260102-000000"), _local, _roaming));

        Assert.Equal("[2]", File.ReadAllText(Path.Combine(_local, "smoke.timers.json")));
    }

    [Fact]
    public void A_copy_inside_the_folder_being_replaced_survives_the_restore()
    {
        // The Default workspace's local folder holds every other workspace and the copies themselves, so moving it
        // aside moves the copy being restored with it.
        var baseDir = Path.Combine(_root, "Default");
        var backups = Path.Combine(baseDir, "backups", "default");
        Directory.CreateDirectory(baseDir);
        Put(baseDir, "notes.json", "old");

        var copy = Snapshot.Take(backups, new[] { ("local", baseDir) }, keep: 3, skipDirs: new[] { backups }).Folder;
        Put(baseDir, "notes.json", "new");

        var result = Snapshot.Restore(copy, baseDir, _roaming);

        Assert.Equal("old", File.ReadAllText(Path.Combine(baseDir, "notes.json")));
        Assert.NotNull(result.LocalAside);
        // The list the Backup page showed still points at real copies.
        Assert.True(Directory.Exists(copy));
        Assert.Single(Snapshot.Copies(backups));
    }

    /// <summary>
    /// The Default workspace's local root is also the folder that holds every other workspace's data, the copies, and
    /// the two files that describe this PC rather than the workspace. A copy leaves the folders out and carries an older
    /// version of the files, so a restore must put this PC's versions back instead of the copy's.
    /// </summary>
    [Fact]
    public void A_restore_of_the_Default_workspace_keeps_the_other_workspaces_and_this_pc_list()
    {
        var baseDir = Path.Combine(_root, "Pc", "Smoke");
        var backups = Path.Combine(baseDir, "backups", "default");
        var other = Path.Combine(baseDir, "workspaces", "ws2", "local");
        Directory.CreateDirectory(other);
        Put(baseDir, "notes.json", "old");
        Put(other, "keep.json", "untouched");
        Put(baseDir, "workspaces.json", "old list");
        Put(baseDir, "migration.json", "not yet run");

        var copy = Snapshot.Take(backups, new[] { ("local", baseDir) }, keep: 3,
            skipDirs: new[] { backups, Path.Combine(baseDir, "workspaces") }).Folder;

        // The workspace moves on, and so does this PC: a copy of the workspace, a workspace created since, and the
        // migration finished.
        Put(baseDir, "notes.json", "new");
        Put(baseDir, "workspaces.json", "new");
        Put(baseDir, "migration.json", "done");

        SqliteConnection.ClearAllPools();
        Snapshot.Restore(copy, baseDir, _roaming);

        // The workspace's own file is the one from the copy.
        Assert.Equal("old", File.ReadAllText(Path.Combine(baseDir, "notes.json")));

        // This PC's list of workspaces, its migration marker and the other workspaces' folders are the current ones.
        // The old marker in the copy would otherwise run the name migration over the restored data again.
        Assert.Equal("new", File.ReadAllText(Path.Combine(baseDir, "workspaces.json")));
        Assert.Equal("done", File.ReadAllText(Path.Combine(baseDir, "migration.json")));
        Assert.Equal("untouched", File.ReadAllText(Path.Combine(baseDir, "workspaces", "ws2", "local", "keep.json")));

        // The list the Backup page showed still points at real copies, at the paths it named.
        var stillThere = Assert.Single(Snapshot.Copies(backups));
        Assert.Equal(copy, stillThere.Folder);
    }

    /// <summary>
    /// The copy back cannot always finish: a file of the copy can be held by another program. What the failure leaves
    /// behind is what matters - the live root either holds the whole workspace or does not exist at all. Writing the
    /// copy straight into the live root left a root that existed with half the copy in it, which no later start can
    /// tell apart from a finished workspace.
    /// </summary>
    [Fact]
    public void A_restore_whose_copy_cannot_be_written_leaves_no_half_populated_root()
    {
        var parent = Path.GetDirectoryName(_local)!;
        Put(_local, "notes.json", "live");
        Put(_local, "keep.json", "live too");

        var copy = Take();
        // The workspace moves on after the copy was taken: a restore that fails must not quietly drop this file, and a
        // half-written root is exactly how it would drop it.
        Put(_local, "added-after.json", "newer than the copy");

        SqliteConnection.ClearAllPools();
        IOException failure;
        using (var held = new FileStream(Path.Combine(copy, "local", "notes.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            failure = Assert.Throws<IOException>(() => Snapshot.Restore(copy, _local, _roaming));

        Assert.Contains("notes.json", failure.Message);

        // Nothing half-written was left where the workspace belongs, and the folder it was being written into is gone.
        Assert.Empty(Directory.GetDirectories(parent, "local.restoring-*"));

        // The workspace is the whole one it was: the rollback put back the folder the restore had renamed aside, and
        // nothing from the copy stands in it.
        Assert.Equal("live", File.ReadAllText(Path.Combine(_local, "notes.json")));
        Assert.Equal("live too", File.ReadAllText(Path.Combine(_local, "keep.json")));
        Assert.Equal("newer than the copy", File.ReadAllText(Path.Combine(_local, "added-after.json")));
    }

    /// <summary>
    /// The folder a copy is written into before it becomes the workspace. A process killed while it is being filled
    /// leaves it behind, so it must never be taken for the workspace itself, and the next start must still find the
    /// aside folder and put the data back.
    /// </summary>
    [Fact]
    public void A_staging_folder_left_beside_a_missing_workspace_is_never_taken_for_the_workspace()
    {
        Put(_local, "notes.json", "live");

        var aside = _local + ".before-restore-" + Snapshot.Stamp();
        var staging = _local + ".restoring-" + Snapshot.Stamp();
        Directory.Move(_local, aside);
        // What a kill halfway through the copy step leaves: the half-filled folder, and no workspace.
        Directory.CreateDirectory(staging);
        Put(staging, "notes.json", "half of the copy");

        var lines = Snapshot.RecoverInterruptedRestores(_local);

        Assert.Single(lines);
        Assert.Equal("live", File.ReadAllText(Path.Combine(_local, "notes.json")));
        Assert.False(Directory.Exists(aside));
        // The half folder is not the workspace and not put back; it holds nothing that was not in the copy.
        Assert.Equal("half of the copy", File.ReadAllText(Path.Combine(staging, "notes.json")));
    }

    /// <summary>
    /// The hole between moving the live root aside and copying the data back: a start that ends in that gap has no
    /// workspace folder at all, only the .before-restore-* folder the restore left beside it.
    /// </summary>
    [Fact]
    public void A_restore_that_was_cut_off_after_moving_the_data_aside_is_repaired()
    {
        Put(_local, "smoke.timers.json", "[1]");
        AddRows(_local, "smoke.db", 2);

        // An aside folder from an earlier restore of the same root: history, never the one put back.
        var older = _local + ".before-restore-20190101-000000";
        Directory.CreateDirectory(older);
        Put(older, "smoke.timers.json", "[oldest]");

        // The hole itself: the live root renamed aside exactly as a restore does it, then the process died before the
        // copy was written back into it.
        var aside = _local + ".before-restore-" + Snapshot.Stamp();
        SqliteConnection.ClearAllPools();
        Directory.Move(_local, aside);

        var lines = Snapshot.RecoverInterruptedRestores(_local);

        Assert.Single(lines);
        Assert.Contains(Path.GetFileName(aside), lines[0]);
        Assert.True(Directory.Exists(_local));
        Assert.False(Directory.Exists(aside));

        // The workspace is there again, with its files and a database that still opens.
        Assert.Equal("[1]", File.ReadAllText(Path.Combine(_local, "smoke.timers.json")));
        Assert.Equal(2, Rows(Path.Combine(_local, "smoke.db")));

        // The older aside folder is left where it was, and the repaired root is not a copy of it.
        Assert.Equal("[oldest]", File.ReadAllText(Path.Combine(older, "smoke.timers.json")));

        // A root that never had anything moved aside for it has nothing to repair.
        Assert.Empty(Snapshot.RecoverInterruptedRestores(_roaming));
    }

    /// <summary>An existing workspace always wins: recovery must not swap it for an aside folder.</summary>
    [Fact]
    public void A_workspace_that_is_there_is_left_alongside_the_aside_folder_of_an_earlier_restore()
    {
        Put(_local, "smoke.timers.json", "[live]");
        var aside = _local + ".before-restore-20200101-000000";
        Directory.CreateDirectory(aside);
        Put(aside, "smoke.timers.json", "[replaced]");
        Put(aside, "gone.json", "kept as history");

        Assert.Empty(Snapshot.RecoverInterruptedRestores(_local));

        Assert.Equal("[live]", File.ReadAllText(Path.Combine(_local, "smoke.timers.json")));
        Assert.False(File.Exists(Path.Combine(_local, "gone.json")));
        Assert.Equal("[replaced]", File.ReadAllText(Path.Combine(aside, "smoke.timers.json")));
        Assert.Equal("kept as history", File.ReadAllText(Path.Combine(aside, "gone.json")));
    }

    [Fact]
    public void A_restore_can_only_be_armed_for_a_copy_of_this_workspace()
    {
        Put(_local, "smoke.timers.json", "[]");
        var copy = Take();

        // The copies of the workspace in use live under Smoke's own base folder, so a folder from anywhere else -
        // this test's temporary folder, or any path a caller makes up - is refused before anything is written.
        Assert.Throws<InvalidOperationException>(() => PendingRestore.Arm("ws1", copy));
        Assert.Throws<InvalidOperationException>(() => PendingRestore.Arm("ws1", @"C:\Users\Public"));
        Assert.Throws<ArgumentException>(() => PendingRestore.Arm("ws1", ""));
        Assert.False(File.Exists(Path.Combine(_backups, "restore-pending.json")));
    }
}
