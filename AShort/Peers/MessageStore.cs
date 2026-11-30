using System.IO;
using System.Text.Json;
using AShort.Data;

namespace AShort.Peers;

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
}

/// <summary>The latest message with one peer, and how many incoming ones are unread.</summary>
public sealed record MessageThread(string PeerId, string PeerName, string LastText, DateTime LastUtc, int Unread);

internal sealed class MessageDocument
{
    public List<StoredMessage> Messages { get; set; } = new();
}

/// <summary>Message history in %LocalAppData%\AShort\Peers\messages.json. The oldest messages are dropped past <see cref="MaxMessages"/>.</summary>
public sealed class MessageStore
{
    public const int MaxMessages = 5000;

    private readonly string _path;
    private readonly object _lock = new();
    private readonly MessageDocument _doc;

    /// <param name="root">Folder for messages.json. Defaults to %LocalAppData%\AShort\Peers.</param>
    public MessageStore(string? root = null)
    {
        _path = Path.Combine(root ?? Path.Combine(AppDir.Root, "Peers"), "messages.json");
        _doc = JsonFile.LoadOrDefault(_path, () => new MessageDocument());
    }

    /// <summary>Stores a message. A message with an id already stored is ignored, so a retried delivery does not duplicate it.</summary>
    public void Add(StoredMessage message)
    {
        lock (_lock)
        {
            if (_doc.Messages.Any(m => m.Id == message.Id)) return;
            _doc.Messages.Add(message);
            if (_doc.Messages.Count > MaxMessages)
                _doc.Messages.RemoveRange(0, _doc.Messages.Count - MaxMessages);
            Save();
        }
    }

    /// <summary>Replaces the stored message with the same id, for example to record its delivery status.</summary>
    public void Update(StoredMessage message)
    {
        lock (_lock)
        {
            var index = _doc.Messages.FindIndex(m => m.Id == message.Id);
            if (index < 0) return;
            _doc.Messages[index] = message;
            Save();
        }
    }

    public IReadOnlyList<StoredMessage> Thread(string peerId)
    {
        lock (_lock) return _doc.Messages.Where(m => m.PeerId == peerId).ToList();
    }

    /// <summary>One entry per peer, most recent conversation first.</summary>
    public IReadOnlyList<MessageThread> Threads()
    {
        lock (_lock)
        {
            return _doc.Messages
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

    public void MarkRead(string peerId)
    {
        lock (_lock)
        {
            var changed = false;
            for (var i = 0; i < _doc.Messages.Count; i++)
            {
                var m = _doc.Messages[i];
                if (m.PeerId != peerId || m.Read) continue;
                _doc.Messages[i] = m with { Read = true };
                changed = true;
            }
            if (changed) Save();
        }
    }

    private void Save() => JsonFile.WriteAtomic(_path, JsonSerializer.Serialize(_doc));
}
