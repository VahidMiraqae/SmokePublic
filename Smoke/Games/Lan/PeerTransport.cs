using System.Net;
using System.Text.Json;
using Smoke.Peers;
using Smoke.Services;

namespace Smoke.Games.Lan;

/// <summary>StatusCode is null when the other computer could not be reached.</summary>
public sealed record PeerResponse<T>(HttpStatusCode? StatusCode, T? Body)
{
    public bool Ok => StatusCode == HttpStatusCode.OK;
}

/// <summary>
/// The kinds the games own inside Smoke's peer envelopes. They all share one prefix, so Smoke's peer listener
/// hands every one of them to <see cref="GamesFeature"/>.
/// </summary>
public static class GamesKind
{
    public const string Hello = "games.hello";
    public const string Challenge = "games.challenge";
    public const string ChallengeAnswer = "games.challenge.answer";
    public const string ChallengeCancel = "games.challenge.cancel";
    public const string Sync = "games.sync";
    /// <summary>The answer to a request: which request it is, the status, and the body it carries.</summary>
    public const string Reply = "games.reply";
}

/// <summary>What travels inside a "games.reply" envelope.</summary>
public sealed record GamesReply(string? RequestId, int Status, JsonElement Body);

/// <summary>Sends messages to the backend of another player.</summary>
public interface IPeerClient
{
    Task<PeerResponse<Announcement>> HelloAsync(Uri peer, Announcement me);
    Task<PeerResponse<object>> ChallengeAsync(Uri peer, ChallengeRequest request);
    Task<PeerResponse<object>> ReplyAsync(Uri peer, ChallengeReply reply);
    Task<PeerResponse<object>> CancelAsync(Uri peer, ChallengeCancel cancel);
    Task<PeerResponse<GameSync>> SyncAsync(Uri peer, GameSync sync);
}

/// <summary>
/// The game messages over Smoke's own peer channel: an envelope is posted to the peer listener of another computer
/// and that listener answers, which is not something Smoke's channel does on its own - a feature returns nothing.
/// So every request carries a request id, and the answer comes back as a "games.reply" envelope naming that id.
/// A request that is never answered, or a peer that cannot be reached, is the same as before: a null status.
/// </summary>
public sealed class SmokePeerClient : IPeerClient
{
    // PeerClient gives up on a peer after five seconds, so a wait for an answer stops at the same time.
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    /// <summary>What a peer answered: the status and, when the request asked for one, the body.</summary>
    private sealed record Answered(HttpStatusCode Status, JsonElement Body);

    private readonly PeerIdentity _identity;
    private readonly object _lock = new();
    private readonly Dictionary<string, TaskCompletionSource<Answered>> _waiting = [];

    public SmokePeerClient(PeerIdentity identity) => _identity = identity;

    public Task<PeerResponse<Announcement>> HelloAsync(Uri peer, Announcement me) => SendAsync<Announcement>(peer, GamesKind.Hello, me);
    public Task<PeerResponse<object>> ChallengeAsync(Uri peer, ChallengeRequest request) => SendAsync<object>(peer, GamesKind.Challenge, request, readsBody: false);
    public Task<PeerResponse<object>> ReplyAsync(Uri peer, ChallengeReply reply) => SendAsync<object>(peer, GamesKind.ChallengeAnswer, reply, readsBody: false);
    // Nothing to wait for: a withdrawn challenge is simply gone.
    public Task<PeerResponse<object>> CancelAsync(Uri peer, ChallengeCancel cancel) => SendAsync<object>(peer, GamesKind.ChallengeCancel, cancel, readsBody: false, expectsAnswer: false);
    public Task<PeerResponse<GameSync>> SyncAsync(Uri peer, GameSync sync) => SendAsync<GameSync>(peer, GamesKind.Sync, sync);

    /// <summary>Answers the request a peer is waiting on. False when no request is waiting under that id.</summary>
    public bool Answer(string? requestId, HttpStatusCode status, JsonElement body)
    {
        if (requestId is null) return false;
        TaskCompletionSource<Answered>? waiting;
        lock (_lock)
        {
            if (!_waiting.Remove(requestId, out waiting)) return false;
        }
        waiting.TrySetResult(new Answered(status, body));
        return true;
    }

    /// <summary>Posts the answer to a peer, so that the request it is waiting on can finish.</summary>
    public Task<string?> SendReplyAsync(PeerInfo to, string requestId, HttpStatusCode status, object? body = null) =>
        PeerClient.SendAsync(to, new PeerEnvelope(Guid.NewGuid().ToString("N"), GamesKind.Reply, _identity.Id, _identity.Name, DateTime.UtcNow,
            JsonSerializer.SerializeToElement(
                // An answer with nothing to say carries a null: a default JsonElement cannot be written at all.
                new GamesReply(requestId, (int)status, JsonSerializer.SerializeToElement(body, PeerProtocol.JsonOptions)),
                PeerProtocol.JsonOptions)));

    private async Task<PeerResponse<T>> SendAsync<T>(Uri peer, string kind, object message, bool readsBody = true, bool expectsAnswer = true)
    {
        var requestId = Guid.NewGuid().ToString("N");
        // Registered before the message leaves, so that an answer arriving at once is not missed.
        var waiting = expectsAnswer ? WaitFor(requestId) : null;
        try
        {
            var reason = await PeerClient.SendAsync(PeerOf(peer), new PeerEnvelope(requestId, kind, _identity.Id, _identity.Name,
                DateTime.UtcNow, JsonSerializer.SerializeToElement(message, PeerProtocol.JsonOptions)));
            if (waiting is null) return new PeerResponse<T>(reason is null ? HttpStatusCode.OK : null, default);
            // The peer could not be reached, so no answer is coming for it.
            if (reason is not null) { Forget(requestId); return new PeerResponse<T>(null, default); }

            Answered? answered;
            try { answered = await waiting.Task.WaitAsync(ReplyTimeout); }
            catch (Exception e) when (e is TimeoutException or OperationCanceledException) { answered = null; }
            finally { Forget(requestId); }
            // No answer means the peer could not be reached, or did not answer in time: nothing came back.
            if (answered is null) return new PeerResponse<T>(null, default);
            if (!readsBody || answered.Body.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                return new PeerResponse<T>(answered.Status, default);
            try { return new PeerResponse<T>(answered.Status, answered.Body.Deserialize<T>(PeerProtocol.JsonOptions)); }
            catch (Exception e) when (e is JsonException or NotSupportedException) { return new PeerResponse<T>(null, default); }
        }
        catch (Exception e)
        {
            // Nothing escapes: writing, sending or reading an answer fails the same way as a peer that could not be
            // reached. A caller relies on it - LanService.SyncAsync clears a game's syncing flag only once this
            // returns, so a throw here would leave that game on "Syncing" for the rest of the run.
            if (waiting is not null) Forget(requestId);
            ErrorLog.Write("games peer send", e);
            return new PeerResponse<T>(null, default);
        }
    }

    private TaskCompletionSource<Answered> WaitFor(string requestId)
    {
        var waiting = new TaskCompletionSource<Answered>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock) _waiting[requestId] = waiting;
        return waiting;
    }

    private void Forget(string requestId)
    {
        lock (_lock) _waiting.Remove(requestId);
    }

    private PeerInfo PeerOf(Uri peer) => new(_identity.Id, _identity.Name, peer.Host, peer.Port, DateTime.UtcNow);
}
