using System.IO;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The append-only table the logs are kept in inside the workspace database: records added, read newest first, old ones
/// dropped. A log that used to be a file gets its records brought in once, and the ids must not move when the log is
/// trimmed - a file renumbers its records every time, which is what the page noticed as a row changing identity.
/// </summary>
public sealed class AppendTableTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-append-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private AppendTable Open() => new(AppendTable.DatabaseFor(_root), "disk_changes");

    [Fact]
    public void Records_are_read_back_newest_first()
    {
        using var table = Open();
        var at = new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Local);
        table.Add(at, "C:\\Users\\Public\\Downloads", "cleared");
        table.Add(at.AddMinutes(5), "C:\\Windows\\Temp", "cleared");

        var rows = table.Newest(10);
        Assert.Equal(2, rows.Count);
        Assert.Equal("C:\\Windows\\Temp", rows[0].What);
        Assert.Equal("cleared", rows[0].Detail);
        Assert.Equal(at, rows[1].At); // the same moment the file log kept, not a shifted one
    }

    [Fact]
    public void Keeping_the_newest_records_leaves_the_other_ids_alone()
    {
        using var table = Open();
        for (var i = 1; i <= 7; i++) table.Add(DateTime.Now, $"item {i}", "");

        table.KeepNewest(3);

        var rows = table.Newest(10);
        Assert.Equal(3, rows.Count);
        Assert.Equal(new[] { "item 7", "item 6", "item 5" }, rows.Select(r => r.What).ToArray());
        Assert.True(rows[2].Id > 1); // the kept records carry the ids they were given
        Assert.Equal(3, table.Size().Count);
    }

    [Fact]
    public void A_trim_below_its_own_size_drops_nothing()
    {
        using var table = Open();
        table.Add(DateTime.Now, "only one", "");
        table.KeepNewest(500);
        Assert.Single(table.Newest(10));
    }

    [Fact]
    public void Records_from_an_older_file_log_join_the_same_table()
    {
        using (var table = Open())
        {
            var at = new DateTime(2026, 1, 2, 8, 0, 0, DateTimeKind.Local);
            table.AddAll(new[]
            {
                new AppendTable.Row(0, at, "oldest", ""),
                new AppendTable.Row(0, at.AddHours(1), "newer", "detail"),
            });
            table.Add(DateTime.Now, "written after", "");
        }

        using var again = Open();
        var rows = again.Newest(10);
        Assert.Equal(3, rows.Count);
        Assert.Equal("written after", rows[0].What);
        Assert.Equal("oldest", rows[^1].What);
        Assert.Equal("detail", rows[1].Detail);
    }

    [Fact]
    public void A_name_that_is_not_a_plain_table_name_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new AppendTable(AppendTable.DatabaseFor(_root), "kv; DROP TABLE kv"));
    }
}
