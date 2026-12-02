using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using Smoke.Data;
using Smoke.Services;

namespace Smoke.Peers;

/// <summary>Plain text messages and file attachments between peers, kinds "chat.text" and "chat.file". Sending and receiving both go through the message store.</summary>
public sealed class ChatFeature : IPeerFeature
{
    public const string TextKind = "chat.text";
    public const string FileKind = "chat.file";
    public const string EditKind = "chat.edit";
    public const string DeleteKind = "chat.delete";
    public const string SeenKind = "chat.seen";
    public const string TypingKind = "chat.typing";
    /// <summary>How long a typing signal keeps the indicator on, after the last one received.</summary>
    public static readonly TimeSpan TypingWindow = TimeSpan.FromSeconds(6);
    public const int MaxTextLength = 4000;
    public const int MaxAttachmentBytes = 10 * 1024 * 1024;
    public const int MaxAttachmentNameLength = 200;
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);

    private readonly MessageStore _store;
    private readonly PeerIdentity _identity;
    private readonly PeerRegistry _registry;
    private readonly SemaphoreSlim _retryGate = new(1, 1);
    private readonly ConcurrentDictionary<string, DateTime> _typingUntil = new();

    public ChatFeature(MessageStore store, PeerIdentity identity, PeerRegistry registry)
    {
        _store = store;
        _identity = identity;
        _registry = registry;
    }

    public string Prefix => "chat";

    public Task HandleAsync(PeerEnvelope envelope)
    {
        if (envelope.Kind == EditKind) return HandleEdit(envelope);
        if (envelope.Kind == DeleteKind) return HandleDelete(envelope);
        if (envelope.Kind == SeenKind) return HandleSeen(envelope);
        if (envelope.Kind == TypingKind) return HandleTyping(envelope);
        if (envelope.Kind != TextKind && envelope.Kind != FileKind)
            throw new ArgumentException("This peer does not handle that chat message.");

        var peerName = PeerIdentity.CleanName(envelope.FromName);
        var message = new StoredMessage
        {
            Id = envelope.Id,
            PeerId = envelope.From,
            PeerName = peerName,
            Outgoing = false,
            Utc = DateTime.UtcNow,
            Status = MessageStatus.Received,
        };

        if (envelope.Kind == FileKind)
        {
            var (text, name, data) = ReadFile(envelope.Payload);
            _store.SaveAttachment(envelope.Id, data);
            message = message with { Text = text, AttachmentName = name, AttachmentSize = data.Length };
        }
        else
        {
            message = message with { Text = ReadText(envelope.Payload) };
        }
        _typingUntil.TryRemove(envelope.From, out _);
        _store.Add(message);

        // Tell the receiver, like other reminders: a Windows toast that opens the message window when clicked.
        try
        {
            var summary = message.AttachmentName is null
                ? message.Text
                : message.Text.Length == 0 ? $"Attachment: {message.AttachmentName}" : $"{message.Text} (attachment: {message.AttachmentName})";
            var preview = summary.Length > 200 ? summary[..200] + "…" : summary;
            var messageId = ToastStore.Save(peerName, preview, "/messages");
            NotificationLog.Add($"Message from {peerName}", preview);
            ToastService.Show(peerName, preview, messageId);
        }
        catch
        {
            // A failed toast must not fail the incoming message.
        }
        return Task.CompletedTask;
    }

    /// <summary>
    /// Sends text to an online peer and records it. The returned message says whether delivery worked (Status is
    /// Sent or Failed). Throws KeyNotFoundException when the peer is not online, and ArgumentException for bad text.
    /// </summary>
    public Task<StoredMessage> SendTextAsync(string peerId, string text)
    {
        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That peer is not online.");
        var clean = CleanText(text);
        return SendAsync(peer, new StoredMessage { Text = clean });
    }

    /// <summary>
    /// Sends a file, with an optional text, to an online peer and records it. Same result as <see cref="SendTextAsync"/>.
    /// Throws ArgumentException when the file is empty or larger than <see cref="MaxAttachmentBytes"/>.
    /// </summary>
    public Task<StoredMessage> SendFileAsync(string peerId, string? text, string name, byte[] data)
    {
        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That peer is not online.");
        CheckAttachment(data);
        return SendAsync(peer, new StoredMessage
        {
            Text = CleanOptionalText(text),
            AttachmentName = CleanFileName(name),
            AttachmentSize = data.Length,
        }, data);
    }

    private async Task<StoredMessage> SendAsync(PeerInfo peer, StoredMessage draft, byte[]? data = null)
    {
        var message = draft with
        {
            Id = Guid.NewGuid().ToString("N"),
            PeerId = peer.Id,
            PeerName = peer.Name,
            Outgoing = true,
            Utc = DateTime.UtcNow,
            Status = MessageStatus.Sending,
            Read = true,
        };
        if (data is not null) _store.SaveAttachment(message.Id, data);
        _store.Add(message);

        var error = await PeerClient.SendAsync(peer, Envelope(message));
        var final = message with
        {
            Status = error is null ? MessageStatus.Sent : MessageStatus.Failed,
            Error = error,
        };
        _store.Update(final);
        return final;
    }

    /// <summary>
    /// Changes the text of one of your own messages and, when it was delivered, tells the receiver. Returns the
    /// updated message and the reason the receiver was not told (null when it was). Throws KeyNotFoundException when
    /// the message is gone, and ArgumentException when it is not yours, still sending, or the text is bad.
    /// </summary>
    public async Task<(StoredMessage Message, string? PeerError)> EditAsync(string messageId, string? text)
    {
        var message = _store.Find(messageId) ?? throw new KeyNotFoundException("That message no longer exists.");
        if (!message.Outgoing) throw new ArgumentException("Only your own messages can be edited.");
        if (message.Status == MessageStatus.Sending) throw new ArgumentException("Wait until the message has been sent.");
        var clean = message.AttachmentName is null ? CleanText(text) : CleanOptionalText(text);
        var edited = message with { Text = clean, Edited = true };
        _store.Update(edited);
        // A message that never arrived is sent with its new text when it is retried, so only a delivered one needs a change.
        var peerError = edited.Status == MessageStatus.Sent
            ? await SendChangeAsync(edited, EditKind, new { text = clean })
            : null;
        return (edited, peerError);
    }

    /// <summary>
    /// Deletes a message here. For an outgoing message that was delivered, the receiver's copy is deleted too; the
    /// returned string is the reason it was not (null when it was, or when nothing needed telling). Deleting an
    /// incoming message only changes this side.
    /// </summary>
    public async Task<string?> DeleteAsync(string messageId)
    {
        var message = _store.Find(messageId) ?? throw new KeyNotFoundException("That message no longer exists.");
        if (message.Status == MessageStatus.Sending) throw new ArgumentException("Wait until the message has been sent.");
        _store.Remove(message.Id);
        return message.Outgoing && message.Status == MessageStatus.Sent
            ? await SendChangeAsync(message, DeleteKind, new { })
            : null;
    }

    /// <summary>Marks a peer's messages read here and, when anything changed and the peer is online, tells the peer they were seen.</summary>
    public async Task MarkReadAsync(string peerId)
    {
        if (!_store.MarkRead(peerId)) return;
        var peer = _registry.Find(peerId);
        if (peer is null) return;
        await PeerClient.SendAsync(peer, new PeerEnvelope(Guid.NewGuid().ToString("N"), SeenKind, _identity.Id, _identity.Name, DateTime.UtcNow,
            JsonSerializer.SerializeToElement(new { })));
    }

    /// <summary>Tells an online peer that you are typing. Best effort: nothing is stored or retried. Returns false when it could not be delivered.</summary>
    public async Task<bool> SendTypingAsync(string peerId)
    {
        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That peer is not online.");
        return await PeerClient.SendAsync(peer, new PeerEnvelope(Guid.NewGuid().ToString("N"), TypingKind, _identity.Id, _identity.Name, DateTime.UtcNow,
            JsonSerializer.SerializeToElement(new { }))) is null;
    }

    /// <summary>The peers that are typing to this one right now.</summary>
    public IReadOnlyList<string> TypingPeerIds()
    {
        var now = DateTime.UtcNow;
        return _typingUntil.Where(p => p.Value > now).Select(p => p.Key).ToList();
    }

    private Task HandleSeen(PeerEnvelope envelope)
    {
        _store.MarkSeen(envelope.From);
        return Task.CompletedTask;
    }

    private Task HandleTyping(PeerEnvelope envelope)
    {
        _typingUntil[envelope.From] = DateTime.UtcNow + TypingWindow;
        return Task.CompletedTask;
    }

    private async Task<string?> SendChangeAsync(StoredMessage message, string kind, object payload)
    {
        var peer = _registry.Find(message.PeerId);
        if (peer is null) return "That peer is not online.";
        return await PeerClient.SendAsync(peer, new PeerEnvelope(message.Id, kind, _identity.Id, _identity.Name, DateTime.UtcNow,
            JsonSerializer.SerializeToElement(payload)));
    }

    // The receiver's copy of a message has the sender's peer id and the same message id.
    private StoredMessage? FindReceived(PeerEnvelope envelope)
    {
        var m = _store.Find(envelope.Id);
        return m is not null && !m.Outgoing && m.PeerId == envelope.From ? m : null;
    }

    private Task HandleEdit(PeerEnvelope envelope)
    {
        var existing = FindReceived(envelope);
        if (existing is null) return Task.CompletedTask;
        var text = existing.AttachmentName is null
            ? CleanText(ReadString(envelope.Payload, "text"))
            : CleanOptionalText(ReadString(envelope.Payload, "text"));
        _store.Update(existing with { Text = text, Edited = true });
        return Task.CompletedTask;
    }

    private Task HandleDelete(PeerEnvelope envelope)
    {
        if (FindReceived(envelope) is { } existing) _store.Remove(existing.Id);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Sends again the outgoing messages that failed, to every peer that is online now, oldest first. Stops for a peer
    /// at the first failure. The receiver ignores a message id it already has, so a retry never duplicates a message.
    /// </summary>
    public async Task RetryFailedAsync()
    {
        if (!await _retryGate.WaitAsync(0)) return;
        try
        {
            foreach (var peer in _registry.Live())
            {
                var failed = _store.Thread(peer.Id).Where(m => m.Outgoing && m.Status == MessageStatus.Failed).OrderBy(m => m.Utc);
                foreach (var message in failed)
                {
                    var error = await PeerClient.SendAsync(peer, Envelope(message));
                    _store.Update(message with { Status = error is null ? MessageStatus.Sent : MessageStatus.Failed, Error = error });
                    if (error is not null) break;
                }
            }
        }
        finally
        {
            _retryGate.Release();
        }
    }

    /// <summary>Runs <see cref="RetryFailedAsync"/> every <see cref="RetryInterval"/> until cancelled.</summary>
    public async Task RunRetryLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(RetryInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try { await RetryFailedAsync(); }
                catch (Exception ex) { ErrorLog.Write("Message retry", ex); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private PeerEnvelope Envelope(StoredMessage message)
    {
        if (message.AttachmentName is null)
            return new(message.Id, TextKind, _identity.Id, _identity.Name, message.Utc,
                JsonSerializer.SerializeToElement(new { text = message.Text }));

        // A file that is missing from disk goes with no data, and the receiver rejects it.
        var path = _store.AttachmentPath(message.Id);
        var data = path is null ? null : Convert.ToBase64String(File.ReadAllBytes(path));
        return new(message.Id, FileKind, _identity.Id, _identity.Name, message.Utc,
            JsonSerializer.SerializeToElement(new { text = message.Text, name = message.AttachmentName, data }));
    }

    private static (string Text, string Name, byte[] Data) ReadFile(JsonElement payload)
    {
        var text = CleanOptionalText(ReadString(payload, "text"));
        var name = CleanFileName(ReadString(payload, "name"));
        var encoded = ReadString(payload, "data") ?? throw new ArgumentException("The attachment is empty.");
        // Base64 is a third larger than the bytes, so reject an oversized payload before decoding it.
        if (encoded.Length > MaxAttachmentBytes / 3 * 4 + 4) throw new ArgumentException(TooLargeMessage);
        byte[] data;
        try { data = Convert.FromBase64String(encoded); }
        catch (FormatException) { throw new ArgumentException("The attachment could not be read."); }
        CheckAttachment(data);
        return (text, name, data);
    }

    private static string? ReadString(JsonElement payload, string property) =>
        payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string ReadText(JsonElement payload) => CleanText(ReadString(payload, "text"));

    private const string TooLargeMessage = "The attachment is larger than 10 MB.";

    private static void CheckAttachment(byte[] data)
    {
        if (data.Length == 0) throw new ArgumentException("The attachment is empty.");
        if (data.Length > MaxAttachmentBytes) throw new ArgumentException(TooLargeMessage);
    }

    private static string CleanFileName(string? name)
    {
        var clean = Path.GetFileName(name?.Trim() ?? string.Empty);
        if (string.IsNullOrEmpty(clean)) throw new ArgumentException("The attachment has no file name.");
        return clean.Length > MaxAttachmentNameLength ? clean[..MaxAttachmentNameLength] : clean;
    }

    private static string CleanText(string? text)
    {
        var trimmed = CleanOptionalText(text);
        if (trimmed.Length == 0) throw new ArgumentException("The message is empty.");
        return trimmed;
    }

    private static string CleanOptionalText(string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length > MaxTextLength) throw new ArgumentException($"The message is longer than {MaxTextLength} characters.");
        return trimmed;
    }
}
