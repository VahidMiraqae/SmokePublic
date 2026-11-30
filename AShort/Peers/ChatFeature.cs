using System.Text.Json;

namespace AShort.Peers;

/// <summary>Plain text messages between peers, kind "chat.text". Sending and receiving both go through the message store.</summary>
public sealed class ChatFeature : IPeerFeature
{
    public const string TextKind = "chat.text";
    public const int MaxTextLength = 4000;

    private readonly MessageStore _store;
    private readonly PeerIdentity _identity;
    private readonly PeerRegistry _registry;

    public ChatFeature(MessageStore store, PeerIdentity identity, PeerRegistry registry)
    {
        _store = store;
        _identity = identity;
        _registry = registry;
    }

    public string Prefix => "chat";

    public Task HandleAsync(PeerEnvelope envelope)
    {
        if (envelope.Kind != TextKind) throw new ArgumentException("This peer does not handle that chat message.");

        _store.Add(new StoredMessage
        {
            Id = envelope.Id,
            PeerId = envelope.From,
            PeerName = PeerIdentity.CleanName(envelope.FromName),
            Outgoing = false,
            Text = ReadText(envelope.Payload),
            Utc = DateTime.UtcNow,
            Status = MessageStatus.Received,
        });
        return Task.CompletedTask;
    }

    /// <summary>
    /// Sends text to an online peer and records it. The returned message says whether delivery worked (Status is
    /// Sent or Failed). Throws KeyNotFoundException when the peer is not online, and ArgumentException for bad text.
    /// </summary>
    public async Task<StoredMessage> SendTextAsync(string peerId, string text)
    {
        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That peer is not online.");
        var clean = CleanText(text);

        var envelope = new PeerEnvelope(
            Guid.NewGuid().ToString("N"), TextKind, _identity.Id, _identity.Name, DateTime.UtcNow,
            JsonSerializer.SerializeToElement(new { text = clean }));

        var message = new StoredMessage
        {
            Id = envelope.Id,
            PeerId = peer.Id,
            PeerName = peer.Name,
            Outgoing = true,
            Text = clean,
            Utc = envelope.SentUtc,
            Status = MessageStatus.Sending,
            Read = true,
        };
        _store.Add(message);

        var error = await PeerClient.SendAsync(peer, envelope);
        var final = message with
        {
            Status = error is null ? MessageStatus.Sent : MessageStatus.Failed,
            Error = error,
        };
        _store.Update(final);
        return final;
    }

    private static string ReadText(JsonElement payload)
    {
        var text = payload.ValueKind == JsonValueKind.Object
                   && payload.TryGetProperty("text", out var value)
                   && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
        return CleanText(text);
    }

    private static string CleanText(string? text)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed)) throw new ArgumentException("The message is empty.");
        if (trimmed.Length > MaxTextLength) throw new ArgumentException($"The message is longer than {MaxTextLength} characters.");
        return trimmed;
    }
}
