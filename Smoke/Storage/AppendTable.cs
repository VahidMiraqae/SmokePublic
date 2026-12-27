using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Smoke.Storage;

/// <summary>
/// An append-only list of records inside the workspace database, for the things that are a log rather than a document:
/// they are added to, read newest first, and old ones are dropped. The id is the database's own, so it never changes
/// when old rows are dropped - a log kept in a file has to renumber its records every time it is trimmed.
/// </summary>
/// <remarks>
/// The table lives in the same file as the key/value store, so the nightly copy, the integrity check and the workspace
/// switch already cover it. A separate connection is opened for it, which SQLite allows: the file is in WAL mode, so a
/// reader never blocks the writer.
/// </remarks>
public sealed class AppendTable : IDisposable
{
    public sealed record Row(long Id, DateTime At, string What, string Detail);

    private readonly SqliteConnection _db;
    private readonly object _lock = new();
    private readonly string _table;

    /// <summary>The database of a workspace's stored data.</summary>
    public static string DatabaseFor(string workspaceRoot) => KvSqliteStore.DatabaseFor(workspaceRoot);

    public AppendTable(string databasePath, string table)
    {
        // The name goes into the SQL text (identifiers cannot be parameterised), so anything but a plain lower-case
        // name is refused here rather than passed to the engine.
        if (!Regex.IsMatch(table, "^[a-z][a-z0-9_]{0,40}$")) throw new ArgumentException($"'{table}' is not a table name.");
        _table = table;

        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        _db = new SqliteConnection($"Data Source={databasePath};Pooling=false");
        try
        {
            _db.Open();
            // The timeout first: setting the log mode is the one statement here that can want the write lock, and it
            // should wait for it rather than fail at once. synchronous stays at FULL: what the log tables hold is
            // history the user cannot rebuild, so a recorded row is on the disk before the write is called done.
            Execute("PRAGMA busy_timeout=5000; PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;");
            Execute($"""
                CREATE TABLE IF NOT EXISTS "{_table}" (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    at TEXT NOT NULL,
                    what TEXT NOT NULL,
                    detail TEXT NOT NULL
                );
                """);
        }
        catch
        {
            // A half-opened connection would keep the workspace database held for as long as the garbage collector
            // takes to notice it.
            _db.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _db.Close();
            _db.Dispose();
        }
    }

    /// <summary>Adds one record and returns the id it was given.</summary>
    public long Add(DateTime at, string what, string detail)
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = $"INSERT INTO \"{_table}\" (at, what, detail) VALUES ($at, $what, $detail); SELECT last_insert_rowid();";
            command.Parameters.AddWithValue("$at", Text(at));
            command.Parameters.AddWithValue("$what", what ?? string.Empty);
            command.Parameters.AddWithValue("$detail", detail ?? string.Empty);
            return Convert.ToInt64(command.ExecuteScalar());
        }
    }

    /// <summary>Adds records keeping their own time and text, for a log that used to live in a file. The ids the table
    /// hands out are its own; the old ones meant nothing beyond keying a row on screen.</summary>
    public int AddAll(IEnumerable<Row> rows)
    {
        int added = 0;
        lock (_lock)
        {
            using var transaction = _db.BeginTransaction();
            foreach (var row in rows)
            {
                using var command = _db.CreateCommand();
                command.CommandText = $"INSERT INTO \"{_table}\" (at, what, detail) VALUES ($at, $what, $detail)";
                command.Parameters.AddWithValue("$at", Text(row.At));
                command.Parameters.AddWithValue("$what", row.What ?? string.Empty);
                command.Parameters.AddWithValue("$detail", row.Detail ?? string.Empty);
                added += command.ExecuteNonQuery();
            }
            transaction.Commit();
        }
        return added;
    }

    /// <summary>The newest records, newest first.</summary>
    public List<Row> Newest(int take)
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = $"SELECT id, at, what, detail FROM \"{_table}\" ORDER BY id DESC LIMIT $take";
            command.Parameters.AddWithValue("$take", Math.Max(0, take));
            var found = new List<Row>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
                found.Add(new Row(reader.GetInt64(0), Stamp(reader.GetString(1)), reader.GetString(2), reader.GetString(3)));
            return found;
        }
    }

    /// <summary>How many records are held, and how many bytes their text takes.</summary>
    public (int Count, long Bytes) Size()
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = $"SELECT count(*), ifnull(sum(length(at) + length(what) + length(detail)), 0) FROM \"{_table}\"";
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return (0, 0);
            return (reader.GetInt32(0), reader.GetInt64(1));
        }
    }

    /// <summary>Drops records until at most <paramref name="keep"/> of the newest are left, and drops nothing when the
    /// log is already that small.</summary>
    public void KeepNewest(int keep)
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = $"DELETE FROM \"{_table}\" WHERE id <= (SELECT MAX(id) - $keep FROM \"{_table}\")";
            command.Parameters.AddWithValue("$keep", keep);
            command.ExecuteNonQuery();
        }
    }

    // Times are stored as the round-trip ("O") text the JSON files used, so a log read back after an import shows the
    // same moment it did before. Local time, as the file kept it.
    private static string Text(DateTime at) => at.ToString("O", CultureInfo.InvariantCulture);

    private static DateTime Stamp(string text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : default;

    private void Execute(string sql)
    {
        using var command = _db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
