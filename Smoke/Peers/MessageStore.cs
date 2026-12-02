using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Smoke.Data;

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

/// <summary>One line of messages.log: a message (added or replaced), the peer whose incoming messages were marked read, or a deleted message id.</summary>
internal sealed class MessageLogRecord
{
    public StoredMessage? Message { get; set; }
    public string? Read { get; set; }
    public string? Seen { get; set; }
    public string? Deleted { get; set; }
}

/// <summary>
/// Message history in %LocalAppData%\AShort\Peers\messages.log: one JSON record per line, appended as messages change.
/// The log is read into memory on start and compacted when it is damaged or past <see cref="JsonLog.CompactThresholdBytes"/>.
/// The oldest messages are dropped past <see cref="MaxMessages"/>. An existing messages.json is migrated once.
/// </summary>
public sealed class MessageStore
{
    public const int MaxMessages = 5000;

    private static readonly JsonSerializerOptions RecordOptions = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly string _path;
    private readonly string _legacyPath;
    private readonly string _filesDir;
    private readonly object _lock = new();
    private readonly List<StoredMessage> _messages = new();
    private long _logBytes;

    /// <param name="root">Folder for messages.log. Defaults to %LocalAppData%\AShort\Peers.</param>
    public MessageStore(string? root = null)
    {
        var dir = root ?? Path.Combine(AppDir.Root, "Peers");
        _path = Path.Combine(dir, "messages.log");
        _legacyPath = Path.Combine(dir, "messages.json");
        _filesDir = Path.Combine(dir, "files");
        Load();
    }

    private void Load()
    {
        if (!File.Exists(_path) && File.Exists(_legacyPath))
        {
            // One-time migration from the whole-file messages.json. The log is written first; the old file is kept as .migrated.
            var legacy = JsonFile.LoadOrDefault(_legacyPath, () => new MessageDocument());
            foreach (var m in legacy.Messages) Upsert(m);
            Compact();
            if (File.Exists(_legacyPath)) File.Move(_legacyPath, _legacyPath + ".migrated", overwrite: true);
            return;
        }

        var lines = JsonLog.ReadLines(_path, out var endsClean);
        var skipped = false;
        foreach (var line in lines)
        {
            try
            {
                var record = JsonSerializer.Deserialize<MessageLogRecord>(line);
                if (record?.Message is { } m) Upsert(m);
                else if (record?.Read is { } peerId) MarkReadInMemory(peerId);
                else if (record?.Seen is { } seenPeerId) MarkSeenInMemory(seenPeerId);
                else if (record?.Deleted is { } deletedId) _messages.RemoveAll(m => m.Id == deletedId);
            }
            catch (JsonException)
            {
                skipped = true;
            }
        }

        _logBytes = JsonLog.Size(_path);
        // Rewrites the log when a line was cut short or unreadable, or when it has grown large.
        if (skipped || !endsClean || _logBytes > JsonLog.CompactThresholdBytes) Compact();
    }

    /// <summary>Stores a message. A message with an id already stored is ignored, so a retried delivery does not duplicate it.</summary>
    public void Add(StoredMessage message)
    {
        lock (_lock)
        {
            if (_messages.Any(m => m.Id == message.Id)) return;
            Upsert(message);
            AppendRecord(new MessageLogRecord { Message = message });
        }
    }

    /// <summary>Replaces the stored message with the same id, for example to record its delivery status.</summary>
    public void Update(StoredMessage message)
    {
        lock (_lock)
        {
            var index = _messages.FindIndex(m => m.Id == message.Id);
            if (index < 0) return;
            _messages[index] = message;
            AppendRecord(new MessageLogRecord { Message = message });
        }
    }

    /// <summary>Deletes a message and its attachment file. Unknown ids are ignored.</summary>
    public void Remove(string messageId)
    {
        lock (_lock)
        {
            if (_messages.RemoveAll(m => m.Id == messageId) == 0) return;
            var path = AttachmentPath(messageId);
            if (path is not null) File.Delete(path);
            AppendRecord(new MessageLogRecord { Deleted = messageId });
        }
    }

    /// <summary>Writes an attachment's bytes, named by its message id.</summary>
    public void SaveAttachment(string messageId, byte[] data)
    {
        System.IO.Directory.CreateDirectory(_filesDir);
        File.WriteAllBytes(Path.Combine(_filesDir, messageId), data);
    }

    public StoredMessage? Find(string messageId)
    {
        lock (_lock) return _messages.FirstOrDefault(m => m.Id == messageId);
    }

    /// <summary>The attachment file of a message, or null when there is none.</summary>
    public string? AttachmentPath(string messageId)
    {
        if (!Guid.TryParseExact(messageId, "N", out _)) return null;
        var path = Path.Combine(_filesDir, messageId);
        return File.Exists(path) ? path : null;
    }

    public IReadOnlyList<StoredMessage> Thread(string peerId)
    {
        lock (_lock) return _messages.Where(m => m.PeerId == peerId).ToList();
    }

    /// <summary>One entry per peer, most recent conversation first.</summary>
    public IReadOnlyList<MessageThread> Threads()
    {
        lock (_lock)
        {
            return _messages
                .GroupBy(m => m.PeerId)
                .Select(g =>
                {
                    var last = g.Last();
                    return new MessageThread(g.Key, last.PeerName, last.Text, last.Utc, g.Count(m => !m.Outgoing && !m.Read));
                })
                .OrderByDescending(t => t.LastUtc)
                .ToList();
        }
    }

    /// <summary>Marks the incoming messages of a peer as read. Returns true when any changed.</summary>
    public bool MarkRead(string peerId)
    {
        lock (_lock)
        {
            if (!MarkReadInMemory(peerId)) return false;
            AppendRecord(new MessageLogRecord { Read = peerId });
            return true;
        }
    }

    /// <summary>Marks the delivered outgoing messages to a peer as seen by that peer. Returns true when any changed.</summary>
    public bool MarkSeen(string peerId)
    {
        lock (_lock)
        {
            if (!MarkSeenInMemory(peerId)) return false;
            AppendRecord(new MessageLogRecord { Seen = peerId });
            return true;
        }
    }

    /// <summary>Adds a message (dropping the oldest past the cap) or replaces the one with the same id. Used by Add and on load.</summary>
    private void Upsert(StoredMessage message)
    {
        var index = _messages.FindIndex(m => m.Id == message.Id);
        if (index >= 0)
        {
            _messages[index] = message;
            return;
        }
        _messages.Add(message);
        if (_messages.Count > MaxMessages)
            _messages.RemoveRange(0, _messages.Count - MaxMessages);
    }

    private bool MarkReadInMemory(string peerId)
    {
        var changed = false;
        for (var i = 0; i < _messages.Count; i++)
        {
            var m = _messages[i];
            if (m.PeerId != peerId || m.Read) continue;
            _messages[i] = m with { Read = true };
            changed = true;
        }
        return changed;
    }

    private bool MarkSeenInMemory(string peerId)
    {
        var changed = false;
        for (var i = 0; i < _messages.Count; i++)
        {
            var m = _messages[i];
            if (m.PeerId != peerId || !m.Outgoing || m.Seen || m.Status != MessageStatus.Sent) continue;
            _messages[i] = m with { Seen = true };
            changed = true;
        }
        return changed;
    }

    private void AppendRecord(MessageLogRecord record)
    {
        _logBytes = JsonLog.Append(_path, JsonSerializer.Serialize(record, RecordOptions));
        if (_logBytes > JsonLog.CompactThresholdBytes) Compact();
    }

    /// <summary>Rewrites the log with one record per stored message, in order.</summary>
    private void Compact() =>
        _logBytes = JsonLog.Rewrite(_path, _messages.Select(m => JsonSerializer.Serialize(new MessageLogRecord { Message = m }, RecordOptions)));
}
