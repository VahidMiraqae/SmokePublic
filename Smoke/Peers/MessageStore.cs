using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Smoke.Data;
using Smoke.Storage;

namespace Smoke.Peers;

public static class MessageStatus
{
    public const string Sending = "sending";
    public const string Sent = "sent";
    public const string Failed = "failed";
    public const string Received = "received";
}

/// <summary>One plain text message, outgoing or incoming.</summary>
public sealed record StoredMessage
{
    public string Id { get; init; } = string.Empty;
    public string PeerId { get; init; } = string.Empty;
    public string PeerName { get; init; } = string.Empty;
    public bool Outgoing { get; init; }
    public string Text { get; init; } = string.Empty;
    public DateTime Utc { get; init; }
    public string Status { get; init; } = MessageStatus.Received;
    public string? Error { get; init; }
    public bool Read { get; init; }
    /// <summary>True once the receiver has read an outgoing message. Set from the receiver's read receipt.</summary>
    public bool Seen { get; init; }
    /// <summary>File name of the attachment, or null for a text-only message. The bytes live in the store's files folder.</summary>
    public string? AttachmentName { get; init; }
    public long? AttachmentSize { get; init; }
    /// <summary>True once the text of an outgoing message was changed after it was sent.</summary>
    public bool Edited { get; init; }
}

/// <summary>The latest message with one peer, and how many incoming ones are unread.</summary>
public sealed record MessageThread(string PeerId, string PeerName, string LastText, DateTime LastUtc, int Unread);

internal sealed class MessageDocument
{
    public List<StoredMessage> Messages { get; set; } = new();
}

/// <summary>One line of the messages.log older versions kept: a message (added or replaced), the peer whose incoming messages were marked read, or a deleted message id.</summary>
internal sealed class MessageLogRecord
{
    public StoredMessage? Message { get; set; }
    public string? Read { get; set; }
    public string? Seen { get; set; }
    public string? Deleted { get; set; }
}

/// <summary>
/// The message history of a workspace: one row per message in the workspace database, in the order they were stored. The
/// oldest messages are dropped past <see cref="MaxMessages"/>. Attachments stay files, in the store's files folder. The
/// messages.log (or messages.json before it) of an earlier version is read once and then renamed to .imported.
/// </summary>
public sealed class MessageStore : IDisposable
{
    public const int MaxMessages = 5000;

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS peer_messages (
            seq INTEGER PRIMARY KEY AUTOINCREMENT,
            id TEXT NOT NULL UNIQUE,
            peer_id TEXT NOT NULL,
            peer_name TEXT NOT NULL,
            outgoing INTEGER NOT NULL,
            text TEXT NOT NULL,
            utc TEXT NOT NULL,
            status TEXT NOT NULL,
            error TEXT,
            read INTEGER NOT NULL,
            seen INTEGER NOT NULL,
            attachment_name TEXT,
            attachment_size INTEGER,
            edited INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_peer_messages_peer ON peer_messages (peer_id, seq);
        """;

    private const string Columns =
        "id, peer_id, peer_name, outgoing, text, utc, status, error, read, seen, attachment_name, attachment_size, edited";

    /// <summary>The name the old log is remembered under once it has been read; see <see cref="RootDocuments.Handled"/>.</summary>
    private const string ImportName = "peers.messages.log";

    private readonly string _filesDir;
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    /// <param name="root">Folder for the attachments, and for the log of earlier versions. Defaults to the Peers folder of the workspace in use.</param>
    /// <param name="workspaceRoot">Folder holding the workspace database. Defaults to the workspace in use, or to <paramref name="root"/> when that is given.</param>
    public MessageStore(string? root = null, string? workspaceRoot = null)
    {
        var workspace = workspaceRoot ?? root ?? AppDir.Root;
        var dir = root ?? Path.Combine(workspace, "Peers");
        _filesDir = Path.Combine(dir, "files");
        _db = WorkspaceTables.Open(KvSqliteStore.DatabaseFor(workspace), Schema, out var stored);
        try { Import(dir, workspace, stored); }
        catch { _db.Dispose(); throw; }
    }

    public void Dispose()
    {
        lock (_lock) _db.Dispose();
    }

    private void Import(string dir, string workspace, bool stored) => Reach(() =>
    {
        var files = new[] { Path.Combine(dir, "messages.log"), Path.Combine(dir, "messages.json") }.Where(File.Exists).ToList();
        if (files.Count == 0) return 0;

        // Remembered before the file is renamed: one that is held open now must not bring deleted messages back later.
        if (!RootDocuments.Handled(workspace, ImportName))
        {
            using (var transaction = _db.BeginTransaction())
            {
                foreach (var message in ReadOld(files[0])) Insert(message);
                Trim();
                transaction.Commit();
            }
            if (stored) RootDocuments.Mark(workspace, ImportName);
        }
        if (!stored) return 0; // only in memory this time: the old file is still the history
        foreach (var file in files)
            try { File.Move(file, file + ".imported", overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // renamed at a later start
        return files.Count;
    });

    /// <summary>The messages an older version saved. A log line that cannot be read is skipped.</summary>
    private static List<StoredMessage> ReadOld(string path)
    {
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            return JsonFile.LoadOrDefault(path, () => new MessageDocument()).Messages;

        var messages = new List<StoredMessage>();
        foreach (var line in JsonLog.ReadLines(path, out _))
        {
            MessageLogRecord? record;
            try { record = JsonSerializer.Deserialize<MessageLogRecord>(line); }
            catch (JsonException) { continue; }

            if (record?.Message is { } message)
            {
                var index = messages.FindIndex(m => m.Id == message.Id);
                if (index >= 0) messages[index] = message;
                else messages.Add(message);
            }
            else if (record?.Read is { } readPeer)
                Replace(m => m.PeerId == readPeer, m => m with { Read = true });
            else if (record?.Seen is { } seenPeer)
                Replace(m => m.PeerId == seenPeer && m.Outgoing && m.Status == MessageStatus.Sent, m => m with { Seen = true });
            else if (record?.Deleted is { } deleted)
                messages.RemoveAll(m => m.Id == deleted);
        }
        return messages;

        void Replace(Predicate<StoredMessage> which, Func<StoredMessage, StoredMessage> change)
        {
            for (var i = 0; i < messages.Count; i++)
                if (which(messages[i])) messages[i] = change(messages[i]);
        }
    }

    /// <summary>Stores a message. A message with an id already stored is ignored, so a retried delivery does not duplicate it.</summary>
    public void Add(StoredMessage message) => Reach(() =>
    {
        using var transaction = _db.BeginTransaction();
        if (Insert(message) > 0) Trim();
        transaction.Commit();
        return 0;
    });

    /// <summary>Replaces the stored message with the same id, for example to record its delivery status.</summary>
    public void Update(StoredMessage message) => Reach(() => _db.Run(
        """
        UPDATE peer_messages SET peer_id = $p1, peer_name = $p2, outgoing = $p3, text = $p4, utc = $p5, status = $p6,
            error = $p7, read = $p8, seen = $p9, attachment_name = $p10, attachment_size = $p11, edited = $p12
        WHERE id = $p0
        """, Values(message)));

    /// <summary>Deletes a message and its attachment file. Unknown ids are ignored.</summary>
    public void Remove(string messageId) => Reach(() =>
    {
        // The file first, as before: when it cannot be deleted the message stays, and the user can try again.
        if (Find(messageId) is null) return 0;
        if (AttachmentPath(messageId) is { } path) File.Delete(path);
        return _db.Run("DELETE FROM peer_messages WHERE id = $p0", messageId);
    });

    /// <summary>Writes an attachment's bytes, named by its message id.</summary>
    public void SaveAttachment(string messageId, byte[] data)
    {
        System.IO.Directory.CreateDirectory(_filesDir);
        File.WriteAllBytes(Path.Combine(_filesDir, messageId), data);
    }

    public StoredMessage? Find(string messageId) =>
        Reach(() => Read($"SELECT {Columns} FROM peer_messages WHERE id = $p0", messageId).FirstOrDefault());

    /// <summary>The attachment file of a message, or null when there is none.</summary>
    public string? AttachmentPath(string messageId)
    {
        if (!Guid.TryParseExact(messageId, "N", out _)) return null;
        var path = Path.Combine(_filesDir, messageId);
        return File.Exists(path) ? path : null;
    }

    public IReadOnlyList<StoredMessage> Thread(string peerId) =>
        Reach(() => Read($"SELECT {Columns} FROM peer_messages WHERE peer_id = $p0 ORDER BY seq", peerId));

    /// <summary>One entry per peer, most recent conversation first.</summary>
    public IReadOnlyList<MessageThread> Threads() => Reach(() =>
    {
        using var command = _db.Command("""
            SELECT m.peer_id, m.peer_name, m.text, m.utc, t.unread
            FROM (SELECT max(seq) AS last, sum(outgoing = 0 AND read = 0) AS unread FROM peer_messages GROUP BY peer_id) t
            JOIN peer_messages m ON m.seq = t.last
            """);
        using var reader = command.ExecuteReader();
        var threads = new List<MessageThread>();
        while (reader.Read())
            threads.Add(new MessageThread(reader.GetString(0), reader.GetString(1), reader.GetString(2), Moment(reader.GetString(3)), reader.GetInt32(4)));
        return threads.OrderByDescending(t => t.LastUtc).ToList();
    });

    /// <summary>Marks the incoming messages of a peer as read. Returns true when any changed.</summary>
    public bool MarkRead(string peerId) =>
        Reach(() => _db.Run("UPDATE peer_messages SET read = 1 WHERE peer_id = $p0 AND read = 0", peerId)) > 0;

    /// <summary>Marks the delivered outgoing messages to a peer as seen by that peer. Returns true when any changed.</summary>
    public bool MarkSeen(string peerId) => Reach(() => _db.Run(
        "UPDATE peer_messages SET seen = 1 WHERE peer_id = $p0 AND outgoing = 1 AND seen = 0 AND status = $p1", peerId, MessageStatus.Sent)) > 0;

    private int Insert(StoredMessage message) => _db.Run(
        $"INSERT OR IGNORE INTO peer_messages ({Columns}) VALUES ($p0, $p1, $p2, $p3, $p4, $p5, $p6, $p7, $p8, $p9, $p10, $p11, $p12)", Values(message));

    // Drops the oldest messages past the cap.
    private void Trim() => _db.Run(
        "DELETE FROM peer_messages WHERE seq <= (SELECT seq FROM peer_messages ORDER BY seq DESC LIMIT 1 OFFSET $p0)", MaxMessages);

    // In the order of Columns.
    private static object?[] Values(StoredMessage m) =>
    [
        m.Id, m.PeerId, m.PeerName, m.Outgoing, m.Text, m.Utc.ToString("O", CultureInfo.InvariantCulture), m.Status, m.Error,
        m.Read, m.Seen, m.AttachmentName, m.AttachmentSize, m.Edited,
    ];

    private List<StoredMessage> Read(string sql, params object?[] values)
    {
        using var command = _db.Command(sql, values);
        using var reader = command.ExecuteReader();
        var found = new List<StoredMessage>();
        while (reader.Read())
            found.Add(new StoredMessage
            {
                Id = reader.GetString(0),
                PeerId = reader.GetString(1),
                PeerName = reader.GetString(2),
                Outgoing = reader.GetBoolean(3),
                Text = reader.GetString(4),
                Utc = Moment(reader.GetString(5)),
                Status = reader.GetString(6),
                Error = reader.IsDBNull(7) ? null : reader.GetString(7),
                Read = reader.GetBoolean(8),
                Seen = reader.GetBoolean(9),
                AttachmentName = reader.IsDBNull(10) ? null : reader.GetString(10),
                AttachmentSize = reader.IsDBNull(11) ? null : reader.GetInt64(11),
                Edited = reader.GetBoolean(12),
            });
        return found;
    }

    private static DateTime Moment(string text) => DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private T Reach<T>(Func<T> action)
    {
        lock (_lock) return WorkspaceTables.Reach("The message history", action);
    }
}
