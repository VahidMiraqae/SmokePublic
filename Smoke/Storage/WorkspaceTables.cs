using System.IO;
using Microsoft.Data.Sqlite;
using Smoke.Services;

namespace Smoke.Storage;

/// <summary>
/// Opens the workspace database for a feature that keeps a table of its own in it, beside the key/value data. SQLite
/// allows the extra connection: the file is in WAL mode, so a reader never blocks the writer, and the nightly copy, the
/// integrity check and a restore cover the table without knowing about it.
/// </summary>
internal static class WorkspaceTables
{
    /// <summary>
    /// The open connection with <paramref name="schema"/> applied: statements that do nothing when they already ran, with
    /// any PRAGMA last. A
    /// database that cannot be opened must not stop the app from starting, so the feature then works in memory for this
    /// run: <paramref name="stored"/> is false, the reason is in the error log, and nothing may be removed from the old
    /// place the data came from.
    /// </summary>
    public static SqliteConnection Open(string databasePath, string schema, out bool stored)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
            // Not pooled: a pooled connection keeps the file open after Dispose, and Smoke moves and deletes whole
            // workspace folders. The full sync level because this is data the user cannot rebuild.
            var db = Connect($"Data Source={databasePath};Pooling=false",
                "PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;", schema);
            stored = true;
            return db;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write("workspace database", ex);
            stored = false;
            return Connect("Data Source=:memory:;Pooling=false", null, schema);
        }
    }

    private static SqliteConnection Connect(string source, string? settings, string schema)
    {
        var db = new SqliteConnection(source);
        try
        {
            db.Open();
            // Two commands on purpose: a PRAGMA answers with a row, and the driver swallows the error of any statement
            // that follows a row in the same command - a file that is not a database would then look like one that works.
            if (settings is not null) db.Run(settings);
            db.Run(schema);
            return db;
        }
        catch
        {
            db.Dispose(); // a half-opened connection would hold the file until the garbage collector notices it
            throw;
        }
    }

    /// <summary>Runs an action on the database and reports a failure the way a store kept in a file does.</summary>
    public static T Reach<T>(string what, Func<T> action)
    {
        try { return action(); }
        catch (SqliteException ex) { throw new IOException($"{what} could not be reached: {ex.Message}", ex); }
    }

    /// <summary>A command with its parameters named $p0, $p1, ... in the order given.</summary>
    public static SqliteCommand Command(this SqliteConnection db, string sql, params object?[] values)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$p" + i, values[i] ?? DBNull.Value);
        return command;
    }

    /// <summary>Runs one statement and returns how many rows it changed.</summary>
    public static int Run(this SqliteConnection db, string sql, params object?[] values)
    {
        using var command = db.Command(sql, values);
        return command.ExecuteNonQuery();
    }
}
