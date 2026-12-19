using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// What a workspace snapshot actually contains. The point of these tests is the SQLite part: a copied .db has to open
/// and hold the rows, which a plain file copy does not guarantee while the app is writing.
/// </summary>
public class SnapshotTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-snapshot-" + Guid.NewGuid().ToString("N"));
    private readonly string _backups;
    private readonly string _data;

    public SnapshotTests()
    {
        _backups = Path.Combine(_root, "backups");
        _data = Path.Combine(_root, "data");
        Directory.CreateDirectory(_data);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private string MakeDatabase(string name, int rows)
    {
        var path = Path.Combine(_data, name);
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText = "PRAGMA journal_mode=WAL; CREATE TABLE t (id INTEGER PRIMARY KEY, body TEXT);";
            setup.ExecuteNonQuery();
            for (var i = 0; i < rows; i++)
            {
                using var insert = connection.CreateCommand();
                insert.CommandText = "INSERT INTO t (body) VALUES ($body)";
                insert.Parameters.AddWithValue("$body", $"row {i}");
                insert.ExecuteNonQuery();
            }
        }
        return path;
    }

    private static (int Rows, string Check) Inspect(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path}");
        connection.Open();
        using var count = connection.CreateCommand();
        count.CommandText = "SELECT count(*) FROM t";
        var rows = Convert.ToInt32(count.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA integrity_check";
        return (rows, Convert.ToString(check.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) ?? "");
    }

    [Fact]
    public void Json_files_are_copied_and_the_database_arrives_as_a_working_copy()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.todos.json"), """[{"id":"a"}]""");
        Directory.CreateDirectory(Path.Combine(_data, "nested"));
        File.WriteAllText(Path.Combine(_data, "nested", "note.txt"), "kept");
        MakeDatabase("smoke.db", 3);

        var result = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);

        Assert.Empty(result.Skipped);
        Assert.Equal("""[{"id":"a"}]""", File.ReadAllText(Path.Combine(result.Folder, "data", "smoke.todos.json")));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(result.Folder, "data", "nested", "note.txt")));

        var copy = Path.Combine(result.Folder, "data", "smoke.db");
        Assert.Equal((3, "ok"), Inspect(copy));
    }

    [Fact]
    public void The_wal_side_files_are_left_out_because_the_copy_already_contains_them()
    {
        var db = MakeDatabase("netdata.db", 1);
        using (var writing = new SqliteConnection($"Data Source={db}"))
        {
            writing.Open();
            using var keep = writing.CreateCommand();
            keep.CommandText = "INSERT INTO t (body) VALUES ('still in the wal')"; // no checkpoint: the wal holds it
            keep.ExecuteNonQuery();

            var result = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);

            var copied = Directory.GetFiles(result.Folder, "*", SearchOption.AllDirectories)
                .Select(Path.GetFileName)
                .ToArray();
            Assert.DoesNotContain(copied, name => name.EndsWith("-wal", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(copied, name => name.EndsWith("-shm", StringComparison.OrdinalIgnoreCase));

            // The write that never reached the main file is still in the snapshot.
            Assert.Equal(2, Inspect(Path.Combine(result.Folder, "data", "netdata.db")).Rows);
        }
    }

    [Fact]
    public void A_database_that_cannot_be_vacuumed_is_reported_and_the_rest_of_the_snapshot_still_happens()
    {
        File.WriteAllText(Path.Combine(_data, "broken.db"), "this is not a database");
        File.WriteAllText(Path.Combine(_data, "smoke.timers.json"), "[]");

        var result = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);

        Assert.Single(result.UnreadableDatabases);
        Assert.Contains(Path.Combine("data", "broken.db"), result.UnreadableDatabases[0]);
        Assert.Equal("[]", File.ReadAllText(Path.Combine(result.Folder, "data", "smoke.timers.json")));
    }

    [Fact]
    public void A_database_in_a_folder_the_snapshot_skips_is_not_checked()
    {
        // A browser profile holds databases another program has locked; being locked is not damage to Smoke's data.
        File.WriteAllText(Path.Combine(_data, "broken.db"), "this is not a database");
        var profile = Path.Combine(_data, "WebView2", "EBWebView", "Default");
        Directory.CreateDirectory(profile);
        File.WriteAllText(Path.Combine(profile, "declarative_performance_observer.db"), "this is not a database");

        Assert.Single(Snapshot.UnreadableDatabases(_data, null, ["WebView2"]).ToList());
        Assert.Equal(2, Snapshot.UnreadableDatabases(_data).Count()); // without the skip list, as it used to be
    }

    [Fact]
    public void Only_the_newest_snapshots_are_kept()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1");
        for (var i = 0; i < 4; i++)
        {
            Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 2);
            Thread.Sleep(1100); // the folder name is a second-resolution timestamp
        }

        var left = Directory.GetDirectories(_backups).Select(Path.GetFileName).ToArray();

        Assert.Equal(2, left.Length);
        Assert.Equal(new[] { "data" }, Directory.GetDirectories(Path.Combine(_backups, left.Max()!)).Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void A_named_folder_can_be_left_out_because_it_is_rebuilt_from_the_real_files()
    {
        Directory.CreateDirectory(Path.Combine(_data, "gallery-thumbs"));
        File.WriteAllText(Path.Combine(_data, "gallery-thumbs", "a.jpg"), "thumb");
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1");

        var result = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3, skipNames: new[] { "gallery-thumbs" });

        Assert.Equal("1", File.ReadAllText(Path.Combine(result.Folder, "data", "smoke.a.json")));
        Assert.Empty(Directory.GetDirectories(Path.Combine(result.Folder, "data")));
    }

    [Fact]
    public void A_snapshot_skips_the_folder_its_own_snapshots_live_in()
    {
        // How the service runs it for the default workspace: the workspace folder contains the shared backups folder.
        var parent = Path.Combine(_data, "backups");
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1");

        Snapshot.Take(parent, new[] { ("self", _data) }, keep: 3, skipDirs: new[] { parent });
        var second = Snapshot.Take(parent, new[] { ("self", _data) }, keep: 3, skipDirs: new[] { parent });

        // Each completed copy carries its own info.json record; everything else in it is a copied file.
        var copied = Directory.GetFiles(second.Folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(second.Folder, f))
            .Where(f => f != "info.json")
            .ToArray();

        Assert.Equal(new[] { Path.Combine("self", "smoke.a.json") }, copied);
    }

    [Fact]
    public void A_cache_folder_is_skipped_by_directory_name_but_a_file_of_the_same_name_is_kept()
    {
        Directory.CreateDirectory(Path.Combine(_data, "Hosts", "8080"));
        File.WriteAllText(Path.Combine(_data, "Hosts", "8080", "app.dll"), "built");
        Directory.CreateDirectory(Path.Combine(_data, "notes"));
        File.WriteAllText(Path.Combine(_data, "notes", "Hosts"), "a file that happens to be called Hosts");

        var result = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3, skipNames: new[] { "Hosts" });

        Assert.Equal("a file that happens to be called Hosts",
            File.ReadAllText(Path.Combine(result.Folder, "data", "notes", "Hosts")));
        Assert.False(File.Exists(Path.Combine(result.Folder, "data", "Hosts", "8080", "app.dll")));
    }

    [Fact]
    public void The_last_completed_copy_is_recorded_and_the_copies_on_disk_are_listed_newest_first()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1234");

        Assert.Null(Snapshot.LastRunUtc(_backups));
        Assert.Empty(Snapshot.Copies(_backups));

        var first = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);
        Snapshot.WriteMarker(_backups, first.Folder, 0, 0);
        Thread.Sleep(1100); // folder names are second-precise
        File.WriteAllText(Path.Combine(_data, "smoke.b.json"), "56789");
        var second = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);
        Snapshot.WriteMarker(_backups, second.Folder, 0, 0);

        var last = Snapshot.LastRunUtc(_backups)!.Value;
        Assert.True((DateTime.UtcNow - last).TotalMinutes < 1);

        var listed = Snapshot.Copies(_backups);
        Assert.Equal(2, listed.Count);
        Assert.Equal(second.Folder, listed[0].Folder);
        Assert.Equal(2, listed[0].Files); // the newer copy holds both json files
        Assert.Equal(1, listed[1].Files); // the older one was taken before the second file existed
        Assert.Equal(9, listed[0].Bytes); // "1234" and "56789", with nothing added on the way in
    }

    [Fact]
    public void A_copy_that_never_finished_is_never_listed_as_one_of_the_copies()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1");
        var taken = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);

        Directory.CreateDirectory(Path.Combine(_backups, Snapshot.Stamp() + ".partial"));

        Assert.Equal(1, Snapshot.Copies(_backups).Count);
        Assert.Equal(taken.Folder, Snapshot.Copies(_backups)[0].Folder);
    }

    [Fact]
    public void A_run_starts_from_empty_rather_than_from_a_half_copy_left_by_a_killed_run()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1");
        var stale = Path.Combine(_backups, Snapshot.Stamp() + ".partial");
        Directory.CreateDirectory(stale);
        File.WriteAllText(Path.Combine(stale, "something-left-behind.json"), "from the killed run");

        var taken = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);

        Assert.False(File.Exists(Path.Combine(taken.Folder, "something-left-behind.json")));
        Assert.Empty(Directory.GetDirectories(_backups, "*.partial"));
        Assert.Equal(1, Snapshot.Copies(_backups).Count);
    }

    /// <summary>An attempt that produced nothing leaves no folder, so without a record of its own the Backup page keeps
    /// saying "no copy has been made yet" - or showing an old copy - while the schedule fails every half hour.</summary>
    [Fact]
    public void An_attempt_that_produced_no_copy_says_so_where_the_copies_are()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1");
        Directory.CreateDirectory(Path.Combine(_backups, Snapshot.Stamp() + ".partial")); // what a killed run leaves

        Assert.Null(Snapshot.LastFailure(_backups));

        Snapshot.WriteFailure(_backups, "the copy did not finish", new IOException("the disk said no"));

        var failure = Snapshot.LastFailure(_backups)!.Value;
        Assert.Equal("the copy did not finish", failure.GetProperty("reason").GetString());
        Assert.Contains("IOException", failure.GetProperty("error").GetString());
        Assert.True(failure.GetProperty("failedAtUtc").TryGetDateTime(out var failedAt));
        Assert.True((DateTime.UtcNow - failedAt).TotalMinutes < 1);

        // The half folder is cleared with the record, and the failure is not mistaken for a completed run.
        Assert.Empty(Directory.GetDirectories(_backups, "*.partial"));
        Assert.Null(Snapshot.LastRunUtc(_backups));

        // A copy that does finish forgets the failure, so the page stops saying it.
        var taken = Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);
        Snapshot.WriteMarker(_backups, taken.Folder, 0, 0);
        Snapshot.ClearFailure(_backups);
        Assert.Null(Snapshot.LastFailure(_backups));
        Assert.Equal(1, Snapshot.Copies(_backups).Count);
    }

    [Fact]
    public void A_copy_reports_what_the_run_recorded_about_it()
    {
        File.WriteAllText(Path.Combine(_data, "smoke.a.json"), "1234");
        MakeDatabase("smoke.db", 2);

        Snapshot.Take(_backups, new[] { ("data", _data) }, keep: 3);
        var listed = Snapshot.Copies(_backups);

        var copy = listed[0];
        Assert.Equal(2, copy.Files); // the json file and the database
        Assert.True(copy.Bytes > "1234".Length);
        Assert.Equal(0, copy.UnreadableFiles);
        Assert.Equal(0, copy.UnreadableDatabases);
    }

    [Fact]
    public void Readable_tells_a_usable_database_from_a_file_that_lost_its_pages()
    {
        var good = MakeDatabase("check.db", 2);

        Assert.True(Snapshot.Readable(good));
        Assert.False(Snapshot.Readable(Path.Combine(_data, "missing.db")));

        var damaged = Path.Combine(_data, "damaged.db");
        File.WriteAllBytes(damaged, new byte[100_000]);
        Assert.False(Snapshot.Readable(damaged));
    }
}
