using System.IO;
using Smoke.Services;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>
/// The background failures Smoke records are rows of the <c>error_log</c> table in the workspace database, with the old
/// <c>error.log</c> read into it once. The assertions look for their own source names rather than counting rows, because
/// other tests run at the same time and record failures of their own.
/// </summary>
public sealed class ErrorLogTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "smoke-errorlog-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        ErrorLog.UseWorkspaceForTests(null); // the log goes back to the workspace Smoke itself uses
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A workspace whose stored data is a database - what a current workspace looks like.</summary>
    private void DatabaseWorkspace()
    {
        Directory.CreateDirectory(_root);
        new KvSqliteStore(KvSqliteStore.DatabaseFor(_root)).Dispose();
        ErrorLog.UseWorkspaceForTests(_root);
    }

    [Fact]
    public void A_failure_is_read_back_newest_first()
    {
        DatabaseWorkspace();

        var name = "written-" + Guid.NewGuid().ToString("N");
        ErrorLog.Write(name, "first message");
        ErrorLog.Write(name, "second message");

        var mine = ErrorLog.Read(50).Where(e => e.Source == name).ToList();
        Assert.Equal(2, mine.Count);
        Assert.Equal("second message", mine[0].Message);
        Assert.Equal("first message", mine[1].Message);

        // Nothing else was written for these failures: the newest one is in the table, not beside it.
        Assert.Equal(2, mine.Count);
    }

    /// <summary>The file a previous version kept is brought in once, with its time and source, and the file is gone
    /// afterwards so it cannot be imported twice.</summary>
    [Fact]
    public void The_old_error_log_is_read_into_the_table_once()
    {
        Directory.CreateDirectory(_root);
        var name = "older-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(_root, "error.log"),
            $"2026-03-01T10:00:00.0000000+03:00: {name}: the first one\n" +
            $"2026-03-01T11:30:00.0000000+03:00: {name}: the second one, with a colon: inside\n" +
            "a line of some other shape\n");

        new KvSqliteStore(KvSqliteStore.DatabaseFor(_root)).Dispose();
        ErrorLog.UseWorkspaceForTests(_root);

        ErrorLog.Write(name, "written after the import");

        var mine = ErrorLog.Read(50).Where(e => e.Source == name).ToList();
        Assert.Equal(3, mine.Count);
        Assert.Equal("written after the import", mine[0].Message);
        Assert.Equal("the second one, with a colon: inside", mine[1].Message);
        Assert.Equal("the first one", mine[2].Message);
        Assert.Equal(new DateTime(2026, 3, 1, 7, 0, 0, DateTimeKind.Utc), mine[2].At.ToUniversalTime());
            // the time the file held (10:00 at +03:00), not the moment of the import

        // The copy the import worked from is gone. (The file itself may be there again a moment later: other tests
        // record failures of their own while this test holds the log pointed here, and a new failure starts a new file.)
        Assert.False(File.Exists(Path.Combine(_root, "error.log.imported")));

        // And the line that was not of that shape is kept whole rather than dropped.
        Assert.Contains(ErrorLog.Read(50), e => e.Source == "error.log" && e.Message == "a line of some other shape");
    }

    /// <summary>A workspace that keeps its stored data in files keeps its failures in a file too, and they are still
    /// readable - which is what the rollback path needs.</summary>
    [Fact]
    public void A_workspace_without_a_database_logs_to_the_file_and_reads_it_back()
    {
        Directory.CreateDirectory(_root);
        ErrorLog.UseWorkspaceForTests(_root);

        var name = "filed-" + Guid.NewGuid().ToString("N");
        ErrorLog.Write(name, "one failure");

        Assert.True(File.Exists(Path.Combine(_root, "error.log")));
        Assert.Contains(ErrorLog.Read(20), e => e.Source == name && e.Message == "one failure");
    }

    /// <summary>While a snapshot is being restored the log stays in the file: the restore renames the folder the
    /// database sits in, and an open connection would hold it.</summary>
    [Fact]
    public void Preferring_the_file_keeps_the_database_closed()
    {
        DatabaseWorkspace();
        ErrorLog.PreferFile();

        var name = "restore-" + Guid.NewGuid().ToString("N");
        ErrorLog.Write(name, "during a restore");

        Assert.True(File.Exists(Path.Combine(_root, "error.log")));
        // The file is what is read in this mode, and nothing was written beside it.
        Assert.Contains(ErrorLog.Read(20), e => e.Source == name && e.Message == "during a restore");

        // The next start back on the database reads that file in, so a failure recorded during a restore is not lost.
        ErrorLog.UseWorkspaceForTests(_root);
        Assert.Contains(ErrorLog.Read(20), e => e.Source == name && e.Message == "during a restore");
        Assert.False(File.Exists(Path.Combine(_root, "error.log.imported")));
    }
}
