using System.Net;
using System.Text.Json;
using Smoke.Peers;

namespace Smoke.Games.Lan;

/// <summary>
/// The LAN games of this computer, over Smoke's peer channel. Kinds: "games.hello" (a peer says what it is up to),
/// "games.challenge" (a peer asks to play), "games.challenge.answer" (the answer to one of ours),
/// "games.challenge.cancel" (a challenge is withdrawn), "games.sync" (moves and results to merge), and "games.reply",
/// which carries the status - and the body, for a hello or a sync - of the request the peer made.
/// The prefix is "games", not "game": Smoke.Peers.GameFeature owns "game" for the Minesweeper races.
/// </summary>
public sealed class GamesFeature : IPeerFeature
{
    private readonly LanService _lan;
    private readonly PeerRegistry _registry;
    private readonly SmokePeerClient _client;

    public GamesFeature(LanService lan, PeerRegistry registry, SmokePeerClient client) => (_lan, _registry, _client) = (lan, registry, client);

    public string Prefix => "games";

    public async Task HandleAsync(PeerEnvelope envelope)
    {
        // The answer goes back to where the peer was heard from. A peer Smoke has not heard from cannot be answered.
        var sender = _registry.Find(envelope.From) ?? throw new ArgumentException("That peer is not on the list this Smoke keeps.");
        switch (envelope.Kind)
        {
            case GamesKind.Hello:
                // Answer a newcomer with our own hello, the way the old broadcast discovery did.
                _lan.Seen(Read<Announcement>(envelope));
                await _client.SendReplyAsync(sender, envelope.Id, HttpStatusCode.OK, _lan.Announce());
                break;
            case GamesKind.Challenge:
                await _client.SendReplyAsync(sender, envelope.Id, _lan.OnChallenge(Read<ChallengeRequest>(envelope), LanService.AddressOf(sender)));
                break;
            case GamesKind.ChallengeAnswer:
                await _client.SendReplyAsync(sender, envelope.Id, _lan.OnReply(Read<ChallengeReply>(envelope)));
                break;
            case GamesKind.ChallengeCancel:
                // Nothing to answer: the challenge is gone from both sides once this arrives.
                _lan.OnCancel(Read<ChallengeCancel>(envelope));
                break;
            case GamesKind.Sync:
                var (status, body) = _lan.OnSync(Read<GameSync>(envelope));
                await _client.SendReplyAsync(sender, envelope.Id, status, body);
                break;
            case GamesKind.Reply:
                // A request of ours, answered by the peer: hand it to the client waiting on that id.
                var reply = Read<GamesReply>(envelope);
                _client.Answer(reply.RequestId, (HttpStatusCode)reply.Status, reply.Body);
                break;
            default: throw new ArgumentException($"Unknown game message {envelope.Kind}.");
        }
    }

    private static T Read<T>(PeerEnvelope envelope)
    {
        try
        {
            return envelope.Payload.Deserialize<T>(PeerProtocol.JsonOptions) ?? throw new ArgumentException($"The {envelope.Kind} message is empty.");
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            throw new ArgumentException($"The {envelope.Kind} message could not be read.", e);
        }
    }
}
