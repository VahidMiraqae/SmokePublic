using System.IO;
using Smoke.Services;

namespace Smoke.Storage;

/// <summary>
/// The one place that decides where a workspace's key/value data lives: one SQLite file (<c>smoke.db</c>) or one JSON
/// file per key in <c>data\</c>.
/// </summary>
/// <remarks>
/// The JSON folder is never emptied by the switch: <see cref="KvSqliteStore.ImportFiles"/> copies the values and leaves
/// the files alone, so a workspace whose database is damaged can be read again with the flag below turned off. That is
/// also why the import happens once and is remembered - re-reading the old files after the table has been written to
/// would throw away the newer values.
/// </remarks>
public static class KvStores
{
    /// <summary>
    /// False keeps the key/value data in one JSON file per key, as it has always been. True reads and writes the same
    /// workspace from <c>smoke.db</c> instead, importing the JSON folder the first time. Every place that used to read
    /// &lt;workspace&gt;\data as files (workspace transfer, the legacy AShort rename, and writing sync settings into a
    /// workspace that is not the one in use) now goes through <see cref="Open"/>, so switching is this one line.
    /// Flipping it back is safe either way, because importing copies the files rather than moving them.
    /// </summary>
    public static readonly bool UseSqlite = false;

    /// <summary>The database file of a workspace's key/value store.</summary>
    public static string DatabaseFor(string workspaceRoot) => KvSqliteStore.DatabaseFor(workspaceRoot);

    /// <summary>
    /// Opens a workspace's key/value store. The SQLite engine is used when it can be opened at all: a build whose
    /// native SQLite library is missing or a database that will not open must not cost the user its settings, so the
    /// JSON files are used instead and the reason is written to the error log.
    /// </summary>
    public static IKvStore Open(string workspaceRoot)
    {
        var dir = Path.Combine(workspaceRoot, "data");
        if (!UseSqlite) return new KvFileStore(dir);

        try
        {
            var store = new KvSqliteStore(DatabaseFor(workspaceRoot));
            store.ImportFiles(dir);
            return store;
        }
        catch (Exception ex)
        {
            ErrorLog.Write("KvStore", ex);
            return new KvFileStore(dir);
        }
    }

    /// <summary>
    /// The stored text of a key exactly as it is kept, without parsing it. Reading a value the usual way sets aside
    /// text that cannot be parsed, which is right when the app is about to replace it and wrong when the caller only
    /// wants to copy or rename the item - then the text has to survive the read untouched, tag and all.
    /// </summary>
    public static string? StoredText(this IKvStore store, string key)
    {
        string? text = null;
        store.Update(key, current => { text = current; return null; }); // returning null writes nothing
        return text;
    }
}
