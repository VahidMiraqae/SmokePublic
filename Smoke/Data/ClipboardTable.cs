using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Smoke.Storage;

namespace Smoke.Data;

/// <summary>
/// The clipboard history of a workspace: one row per entry in the workspace database, its text encrypted with Windows
/// DPAPI (current user). The history of earlier versions - clipboard.log, or clipboard.json before it - is read once and
/// then deleted: unlike the other old files it is not kept as a way back, because an unpinned copy may not outlive its
/// day. A failure of the database reaches the caller as an <see cref="IOException"/>, which the clipboard listener
/// already treats as "busy, the next copy saves it".
/// </summary>
internal sealed class ClipboardTable : IDisposable
{
    // secure_delete: a removed entry is overwritten in the file, not only unlinked.
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS clipboard (
            id TEXT PRIMARY KEY,
            at TEXT NOT NULL,
            pinned INTEGER NOT NULL,
            text BLOB NOT NULL
        );
        CREATE TABLE IF NOT EXISTS clipboard_state (
            name TEXT PRIMARY KEY,
            value INTEGER NOT NULL
        );
        PRAGMA secure_delete=ON;
        """;

    /// <summary>The name the old files are remembered under once they have been read; see <see cref="RootDocuments.Handled"/>.</summary>
    private const string ImportName = "clipboard.log";

    private readonly SqliteConnection _db;

    public ClipboardTable(string root)
    {
        _db = WorkspaceTables.Open(KvSqliteStore.DatabaseFor(root), Schema, out var stored);
        try { Import(root, stored); }
        catch { _db.Dispose(); throw; }
    }

    public void Dispose() => _db.Dispose();

    private void Import(string root, bool stored) => Guard(() =>
    {
        var log = Path.Combine(root, "clipboard.log");
        var legacy = Path.Combine(root, "clipboard.json");
        if (!File.Exists(log) && !File.Exists(legacy)) return 0;

        // Remembered before the files go: one that cannot be deleted now must not bring removed entries back next time.
        if (!RootDocuments.Handled(root, ImportName))
        {
            var old = ClipboardRules.ReadOld(log, legacy);
            using (var transaction = _db.BeginTransaction())
            {
                foreach (var entry in Enumerable.Reverse(old.Items)) Write(entry);
                if (old.Paused) WritePaused(true);
                transaction.Commit();
            }
            if (!stored) return 0; // only in memory this time: the old files are still the history
            RootDocuments.Mark(root, ImportName);
        }
        if (!stored) return 0;
        File.Delete(log);
        File.Delete(legacy);
        return 0;
    });

    /// <summary>The whole history, newest first. A row this Windows user cannot decrypt is left out.</summary>
    public ClipboardState Load() => Guard(() =>
    {
        var state = new ClipboardState();
        using (var command = _db.Command("SELECT id, at, pinned, text FROM clipboard ORDER BY at DESC, rowid DESC"))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                try
                {
                    var text = ProtectedData.Unprotect((byte[])reader.GetValue(3), null, DataProtectionScope.CurrentUser);
                    state.Items.Add(new ClipEntry
                    {
                        Id = reader.GetString(0),
                        TimeUtc = DateTime.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                        Pinned = reader.GetBoolean(2),
                        Text = Encoding.UTF8.GetString(text),
                    });
                }
                catch (CryptographicException) { }
            }
        using var paused = _db.Command("SELECT value FROM clipboard_state WHERE name = 'paused'");
        state.Paused = paused.ExecuteScalar() is long and not 0;
        return state;
    });

    /// <summary>Saves an entry, new or changed, and removes the ones it pushed out of the list.</summary>
    public void Save(ClipEntry entry, IEnumerable<string>? removed = null) => Guard(() =>
    {
        using var transaction = _db.BeginTransaction();
        Write(entry);
        foreach (var id in removed ?? []) _db.Run("DELETE FROM clipboard WHERE id = $p0", id);
        transaction.Commit();
        return 0;
    });

    public void Remove(IReadOnlyCollection<string> ids) => Guard(() =>
    {
        using var transaction = _db.BeginTransaction();
        foreach (var id in ids) _db.Run("DELETE FROM clipboard WHERE id = $p0", id);
        transaction.Commit();
        return 0;
    });

    /// <summary>Removes the unpinned rows last copied before a moment, including any that could not be decrypted.</summary>
    public void RemoveOlderThan(DateTime utc) => Guard(() => _db.Run("DELETE FROM clipboard WHERE pinned = 0 AND at < $p0", Stamp(utc)));

    public void SetPaused(bool paused) => Guard(() => WritePaused(paused));

    private int WritePaused(bool paused) =>
        _db.Run("INSERT OR REPLACE INTO clipboard_state (name, value) VALUES ('paused', $p0)", paused ? 1 : 0);

    private int Write(ClipEntry entry) =>
        _db.Run("INSERT OR REPLACE INTO clipboard (id, at, pinned, text) VALUES ($p0, $p1, $p2, $p3)",
            entry.Id, Stamp(entry.TimeUtc), entry.Pinned ? 1 : 0,
            ProtectedData.Protect(Encoding.UTF8.GetBytes(entry.Text), null, DataProtectionScope.CurrentUser));

    // Always UTC and always the same length, so the text sorts and compares as the moment does.
    private static string Stamp(DateTime at) => at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static T Guard<T>(Func<T> action) => WorkspaceTables.Reach("The clipboard history", action);
}
