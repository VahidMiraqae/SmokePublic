using System.IO;

namespace Smoke.Storage;

/// <summary>
/// The documents that used to be loose JSON files in the workspace root, and the stored key each one's text went into.
/// The names are written here once, so anything that has to look at a workspace it does not use - the transfer page
/// reading another workspace - names the same documents the running stores use, and can tell which of them that
/// workspace still keeps only as a file.
/// </summary>
internal static class RootDocuments
{
    public const string NotesKey = "notes";
    public const string NotesDeletedKey = "notes.deleted";
    public const string ShortcutsKey = "shortcuts";
    public const string ShortcutsFoldersKey = "shortcuts.folders";
    public const string ShortcutsDeletedKey = "shortcuts.deleted";
    public const string JsonLinksKey = "smoke.json.links";
    public const string JsonPinsKey = "smoke.json.pins";
    public const string TopBarKey = "smoke.topbar";
    public const string TrashKey = "smoke.trash";
    public const string NotificationsKey = "smoke.notifications";
    public const string VaultKey = "smoke.vault";

    /// <summary>The downloads list. It never was a file; it is here because it is private like the ones above.</summary>
    public const string DownloadsKey = "smoke.downloads";

    /// <summary>Each old file and the key its text was copied into, in the order they are imported.</summary>
    public static readonly (string File, string Key)[] Legacy =
    [
        ("notes.json", NotesKey),
        ("notes-deleted.json", NotesDeletedKey),
        ("shortcuts.json", ShortcutsKey),
        ("shortcut-folders.json", ShortcutsFoldersKey),
        ("shortcuts-deleted.json", ShortcutsDeletedKey),
        ("json-links.json", JsonLinksKey),
        ("json-pins.json", JsonPinsKey),
        ("topbar.json", TopBarKey),
        ("trash.json", TrashKey),
        ("notifications.json", NotificationsKey),
        ("vault.json", VaultKey),
    ];

    /// <summary>
    /// Brings every document that is still only a file in <paramref name="root"/> into <paramref name="store"/>, the way
    /// each store does for itself when it is built. A workspace that has not been opened since these documents moved
    /// keeps its notes in <c>notes.json</c> and nowhere else, so anything reading that workspace from the outside has to
    /// do this first. Repeating it costs nothing: a key that holds something keeps what it holds.
    /// </summary>
    public static void ImportAll(IKvStore store, string root)
    {
        foreach (var (file, key) in Legacy) store.ImportRootFile(key, Path.Combine(root, file));
    }

    /// <summary>The documents of <paramref name="root"/> that are still only a file, with how big each one is.</summary>
    public static List<(string Key, long Bytes)> Pending(string root)
    {
        var found = new List<(string, long)>();
        foreach (var (file, key) in Legacy)
        {
            if (Handled(root, key)) continue;
            try
            {
                var path = Path.Combine(root, file);
                if (File.Exists(path)) found.Add((key, new FileInfo(path).Length));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    /// <summary>The keys a page already reads by name (<c>/api/notes</c>, <c>/api/shortcuts</c>) rather than as stored data.</summary>
    public static bool Owned(string key) =>
        key is NotesKey or NotesDeletedKey or ShortcutsKey or ShortcutsFoldersKey or ShortcutsDeletedKey;

    /// <summary>
    /// The keys that are only ever reached through their own page's endpoints. The trash and the vault hold deleted and
    /// live secrets - encrypted, but their names, usernames and addresses are not - and a download's address can carry an access token, so they are never handed out or
    /// written as plain stored data, never put in an export file and never sent to GitHub. A key is compared the way the
    /// stores name it and without case, because the file store's keys are file names.
    /// </summary>
    public static bool Private(string key)
    {
        try { key = KvKeys.Normalize(key); } catch (ArgumentException) { return false; } // no store holds such a key
        return new[] { TrashKey, NotificationsKey, VaultKey, DownloadsKey }.Contains(key, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A key that only makes sense beside its parent document: the deletions and the folder names behind the notes and
    /// the shortcuts. The GitHub file for those two sections is built from the store objects and already contains them,
    /// so they are never a section of their own.
    /// </summary>
    public static bool SubKey(string key) => key is NotesDeletedKey or ShortcutsFoldersKey or ShortcutsDeletedKey;

    /// <summary>
    /// The list of documents this workspace has already been through, kept with the store's own files. It is what makes
    /// the move permanent: a key that stops existing - the user moved it to another workspace, which deletes it from the
    /// source - must not be filled again from the old file the next time that workspace is opened, or the item would be
    /// back in both places.
    /// </summary>
    public static string MarkerFor(string root) => Path.Combine(root, "data", ".root-doc-imports");

    public static bool Handled(string root, string key)
    {
        try
        {
            var marker = MarkerFor(root);
            if (!File.Exists(marker)) return false;
            foreach (var line in File.ReadAllLines(marker))
                if (string.Equals(line.Trim(), key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        catch (Exception ex) { Smoke.Services.ErrorLog.Write($"root document {key}", ex); return false; } // unknown: import again, which is safe
    }

    public static void Mark(string root, string key)
    {
        try
        {
            var marker = MarkerFor(root);
            Directory.CreateDirectory(Path.GetDirectoryName(marker) ?? root);
            File.AppendAllText(marker, key + Environment.NewLine);
        }
        catch (Exception ex) { Smoke.Services.ErrorLog.Write($"root document {key}", ex); } // worst case it is imported again, and the key wins
    }
}
