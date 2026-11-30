using System.Text.Json;

namespace AShort.Peers;

/// <summary>Wire format shared by discovery, the peer listener and the client, so both ends read and write the same names.</summary>
public static class PeerProtocol
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}

/// <summary>Broadcast over UDP so peers on the LAN can find each other. V is the protocol version.</summary>
public sealed record PeerAnnounce(string Id, string Name, int Port, int V = 1);

/// <summary>A peer heard from recently.</summary>
public sealed record PeerInfo(string Id, string Name, string Address, int Port, DateTime LastSeenUtc);

/// <summary>
/// One message between peers. Kind picks the feature that handles it: "chat.text" goes to the chat feature,
/// a future "chess.move" to a chess feature. Payload is feature-specific JSON, so new features need no envelope change.
/// </summary>
public sealed record PeerEnvelope(string Id, string Kind, string From, string FromName, DateTime SentUtc, JsonElement Payload);

/// <summary>A feature that receives envelopes. It owns one kind prefix: the part of Kind before the first dot.</summary>
public interface IPeerFeature
{
    string Prefix { get; }

    /// <summary>Handles one envelope. Throw ArgumentException to reject it; the sender gets a 400 with the message.</summary>
    Task HandleAsync(PeerEnvelope envelope);
}
