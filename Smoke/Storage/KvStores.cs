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
    /// The engine that is live: the key/value data is read and written in <c>smoke.db</c>. Every place that used to read
    /// &lt;workspace&gt;\data as files (workspace transfer, the legacy AShort rename, and writing sync settings into a
    /// workspace that is not the one in use) goes through <see cref="Open"/>, so the engine is chosen in this one line.
    /// The JSON folder stays in &lt;workspace&gt;\data beside the database as the fallback: <see
    /// cref="KvSqliteStore.ImportFiles"/> copies each value once, byte for byte, and leaves the file where it is, so the
    /// tags of the imported values are the tags of the files they came from. Turning this flag back to false is the
    /// rollback - those files are still there, unchanged, and hold every value that was in them when the folder was
    /// imported.
    /// </summary>
    public static readonly bool UseSqlite = true;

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

    /// <summary>
    /// Brings one document that used to be a loose file in the workspace root into the store under <paramref
    /// name="key"/>, the way <see cref="KvSqliteStore.ImportFiles"/> brings in a folder of files: the text is copied as
    /// it is, a key that already holds something keeps what it holds, and the file is left where it is - it is the
    /// rollback, exactly as the <c>data\</c> files are. A caller does this once per instance, never on every read:
    /// re-reading an older file after the key has been written to would throw away the newer value.
    /// </summary>
    /// <remarks>
    /// Handling a document is remembered in the workspace, so it is never done twice. Without that memory, a key that
    /// stops existing - the user moved it to another workspace, which deletes it from the source - would be filled again
    /// from the old file the next time that workspace is opened, and the item would be back in both places.
    /// </remarks>
    public static void ImportRootFile(this IKvStore store, string key, string path)
    {
        var root = Path.GetDirectoryName(path) ?? ".";
        if (RootDocuments.Handled(root, key)) return;

        string text;
        try
        {
            if (!File.Exists(path)) return;
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // not readable right now; the next start imports it
        }

        try { store.Update(key, current => current is null ? text : null); } // null leaves the key alone
        catch (Exception ex) { ErrorLog.Write($"store import {key}", ex); return; }

        RootDocuments.Mark(root, key);
    }
}
