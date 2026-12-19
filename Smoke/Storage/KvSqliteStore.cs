using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Smoke.Data;

namespace Smoke.Storage;

/// <summary>
/// The same key/value storage as <see cref="KvFileStore"/>, kept in one SQLite file per workspace instead of one file
/// per key. The stored text is kept exactly as it was given: every version tag in Smoke is the hash of that text, and
/// sync decides whether to push by comparing those hashes, so re-serialising on the way out would look like a change
/// on every read.
/// </summary>
/// <remarks>
/// One connection stays open for the life of the store, in WAL mode, so readers never block the writer and a second
/// process opening the same file waits instead of failing. Writes are transactions, which is what makes the
/// read-modify-write in <see cref="Update"/> atomic rather than only guarded by an in-process lock.
/// A row whose text is not valid JSON is invisible to <see cref="Get"/> and left out of <see cref="All"/>, exactly as
/// an unparsable file is invisible to the file store. Unlike a file it is never renamed or removed, so
/// <see cref="Keys"/> and <see cref="Size"/> still report it and <see cref="Put"/> replaces it in place.
/// </remarks>
public sealed class KvSqliteStore : IKvStore, IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    /// <summary>The database file of a workspace's key/value store.</summary>
    public static string DatabaseFor(string workspaceRoot) => Path.Combine(workspaceRoot, "smoke.db");

    public KvSqliteStore(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        // Pooling is off on purpose: a pooled connection stays open after Dispose, and Smoke deletes and moves whole
        // workspace folders (deleting a workspace, restoring a snapshot) after closing the store it opened there - a
        // lingering handle turns that into a sharing violation. Only one store per workspace is open at a time anyway.
        _db = new SqliteConnection($"Data Source={databasePath};Pooling=false");
        _db.Open();
        // WAL so a reader never blocks the writer, and synchronous left at FULL on purpose: a committed setting is on
        // the disk, not in the cache. WAL makes a commit cheap in other ways, and dropping to NORMAL with WAL does not
        // fsync the log at commit, which would quietly cost the last few settings on a power cut - so the level is
        // written down here rather than left to the default.
        Execute("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; PRAGMA synchronous=FULL;");
        Execute("""
            CREATE TABLE IF NOT EXISTS kv (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            """);
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _db.Close();
            _db.Dispose();
        }
    }

    public Dictionary<string, JsonElement> All() => Guard("the stored values", () =>
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = "SELECT key, value FROM kv ORDER BY key";
            var found = new Dictionary<string, JsonElement>();
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                // A row whose text cannot be parsed is left out completely, as a file that cannot be parsed is: the app
                // reads the key as absent and sync never offers it as a section, so a damaged value can never be
                // pushed to GitHub as "null" over the copy that is really there. The row itself is left alone.
                if (TryParse(reader.GetString(1), out var value)) found[reader.GetString(0)] = value;
            }
            return found;
        }
    });

    public (JsonElement Value, string Tag) Get(string key) => Guard($"'{key}'", () =>
    {
        var name = KvKeys.Normalize(key);
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = "SELECT value FROM kv WHERE key = $key";
            command.Parameters.AddWithValue("$key", name);
            var stored = command.ExecuteScalar() as string;
            // Text that does not parse reads exactly as an absent key: no value and the tag of nothing. A writer that
            // does hold the tag of the damaged text can still write over it, because PutIfMatch compares the stored
            // text itself, never what Get reported.
            if (stored is null || !TryParse(stored, out var value)) return (Parse(null), KvKeys.Tag(null));
            return (value, KvKeys.Tag(stored));
        }
    });

    public string Put(string key, JsonElement value) => Guard($"'{key}'", () =>
    {
        var name = KvKeys.Normalize(key);
        var text = value.GetRawText();
        lock (_lock)
        {
            using var transaction = _db.BeginTransaction();
            Upsert(name, text);
            transaction.Commit();
        }
        return KvKeys.Tag(text);
    });

    public string PutIfMatch(string key, JsonElement value, string tag) => Guard($"'{key}'", () =>
    {
        var name = KvKeys.Normalize(key);
        var text = value.GetRawText();
        lock (_lock)
        {
            using var transaction = _db.BeginTransaction();
            if (!string.Equals(KvKeys.Tag(Current(name)), tag, StringComparison.OrdinalIgnoreCase)) throw new KvConflictException();
            Upsert(name, text);
            transaction.Commit();
        }
        return KvKeys.Tag(text);
    });

    public void Remove(string key)
    {
        var name = KvKeys.Normalize(key);
        GuardWrite($"'{key}'", () =>
        {
            lock (_lock)
            {
                using var command = _db.CreateCommand();
                command.CommandText = "DELETE FROM kv WHERE key = $key";
                command.Parameters.AddWithValue("$key", name);
                command.ExecuteNonQuery();
            }
        });
    }

    public void Update(string key, Func<string?, string?> change)
    {
        var name = KvKeys.Normalize(key);
        GuardWrite($"'{key}'", () =>
        {
            lock (_lock)
            {
                using var transaction = _db.BeginTransaction();
                var next = change(Current(name));
                if (next is not null) Upsert(name, next);
                transaction.Commit();
            }
        });
    }

    /// <summary>Every key in the table, without the values.</summary>
    public IReadOnlyList<string> Keys() => Guard("the stored keys", () =>
    {
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = "SELECT key FROM kv ORDER BY key";
            var found = new List<string>();
            using var reader = command.ExecuteReader();
            while (reader.Read()) found.Add(reader.GetString(0));
            return found;
        }
    });

    /// <summary>The stored text measured in bytes, not characters - the file store reports the file's length.</summary>
    public long Size(string key) => Guard($"'{key}'", () =>
    {
        var name = KvKeys.Normalize(key);
        lock (_lock)
        {
            using var command = _db.CreateCommand();
            command.CommandText = "SELECT length(CAST(value AS BLOB)) FROM kv WHERE key = $key";
            command.Parameters.AddWithValue("$key", name);
            return command.ExecuteScalar() is long bytes ? bytes : 0;
        }
    });

    /// <summary>
    /// A database that cannot be read or written is reported as Smoke's own failure, with the data left exactly as it
    /// is. Nothing here answers "nothing" when the file is unreadable: a store that did would let the next save write
    /// nothing over the user's notes, which is worse than a page that will not open.
    /// </summary>
    private static T Guard<T>(string what, Func<T> action)
    {
        try { return action(); }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            throw new KvUnavailableException($"{what} could not be read from the workspace database: {ex.Message}");
        }
    }

    private static void GuardWrite(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            throw new KvUnavailableException($"{what} could not be written to the workspace database: {ex.Message}");
        }
    }
    /// <summary>
    /// Copies one JSON file per key into the table, keeping each file's text exactly as it is, and leaves the files
    /// where they are - they are how the same workspace is read again if the database is ever damaged. A folder is
    /// imported once, remembered by a marker beside it: the table is authoritative afterwards, so re-reading an older
    /// file would throw away a newer value. A key that already has a row also keeps the stored value.
    /// </summary>
    /// <returns>How many keys were brought in.</returns>
    public int ImportFiles(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        var marker = Path.Combine(dir, ImportMarker);
        if (File.Exists(marker)) return 0;

        int moved = 0;
        foreach (var file in Directory.GetFiles(dir, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!KvKeys.IsStoredForm(name)) continue;
            string text;
            try { text = File.ReadAllText(file); }
            catch (IOException) { continue; } // locked right now; the next start imports it

            lock (_lock)
            {
                using var transaction = _db.BeginTransaction();
                using var insert = _db.CreateCommand();
                insert.CommandText = "INSERT OR IGNORE INTO kv (key, value, updated_at) VALUES ($key, $value, $at)";
                insert.Parameters.AddWithValue("$key", name);
                insert.Parameters.AddWithValue("$value", text);
                insert.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
                moved += insert.ExecuteNonQuery();
                transaction.Commit();
            }
        }

        // Only marked once every file has been offered, so an interrupted import is tried again next start.
        try { File.WriteAllText(marker, DateTime.UtcNow.ToString("O")); } catch (IOException) { }
        return moved;
    }

    /// <summary>Side file saying a folder's JSON files have already been copied into the table.</summary>
    private const string ImportMarker = ".imported-to-sqlite";

    // Called with the lock held. Reads the stored text of a key, or null when there is none.
    private string? Current(string key)
    {
        using var command = _db.CreateCommand();
        command.CommandText = "SELECT value FROM kv WHERE key = $key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    // Called with the lock held, inside a transaction when the caller opened one.
    private void Upsert(string key, string text)
    {
        using var command = _db.CreateCommand();
        command.CommandText = """
            INSERT INTO kv (key, value, updated_at) VALUES ($key, $value, $at)
            ON CONFLICT(key) DO UPDATE SET value = $value, updated_at = $at
            """;
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", text);
        command.Parameters.AddWithValue("$at", DateTime.UtcNow.ToString("O"));
        command.ExecuteNonQuery();
    }

    private void Execute(string sql)
    {
        using var command = _db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static JsonElement Parse(string? text)
    {
        using var doc = JsonDocument.Parse(text ?? "null");
        return doc.RootElement.Clone();
    }

    // True when the stored text is JSON, and gives the value when it is. A row whose text cannot be parsed (hand-
    // edited, or written by a broken build) reads as nothing at all to Get and is left out of All, which is what the
    // JSON store does with a file it cannot parse. The row is never changed or deleted, only set aside from being
    // read: Keys and Size still report the key, and Put replaces the text and makes the value visible again.
    private static bool TryParse(string text, out JsonElement value)
    {
        try { value = Parse(text); return true; }
        catch (JsonException) { value = default; return false; }
    }
}
