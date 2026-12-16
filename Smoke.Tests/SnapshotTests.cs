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

        var copied = Directory.GetFiles(second.Folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(second.Folder, f))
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
