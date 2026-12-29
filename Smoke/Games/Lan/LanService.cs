using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Smoke.Games.Battleship;
using Smoke.Games.Web;
using Smoke.Peers;

namespace Smoke.Games.Lan;

public sealed record LanSnapshot(PeerView[] Peers, IncomingView[] Incoming, OutgoingView? Outgoing, GameView? Game, BattleView? Battle, FourView? Four, LanGameView[] Games, bool Busy);

/// <summary>
/// Players on the network, challenges and the network games of this computer. State changes happen under one
/// lock; calls to other computers are always made outside it. Changes to a game are saved before the opponent
/// hears of them, so a restart never leaves this computer behind what it has already told others.
/// The players are Smoke's own peers: who is on the list comes from <see cref="PeerRegistry"/>, who they are from
/// <see cref="PeerIdentity"/>, and the messages travel inside Smoke's peer envelopes (see <see cref="PeerTransport"/>).
/// </summary>
public sealed class LanService
{
    private const string StoreName = "network-games";

    private sealed record SavedGames(Guid? Current, SavedPeerGame[] Games);

    private readonly IPeerClient client;
    private readonly StateSignal signal;
    private readonly PeerIdentity profile;
    private readonly GameStore store;
    private readonly PeerRegistry registry;
    private readonly IGameAlerts alerts;
    private readonly ILogger<LanService> logger;

    public LanService(IPeerClient client, StateSignal signal, PeerIdentity profile, GameStore store, PeerRegistry registry, IGameAlerts alerts, ILogger<LanService> logger)
    {
        (this.client, this.signal, this.profile, this.store, this.registry, this.alerts, this.logger) = (client, signal, profile, store, registry, alerts, logger);
        if (store.Load<SavedGames>(StoreName) is not { } saved) return;
        foreach (var game in saved.Games)
        {
            try { _games.Add(PeerGame.Restore(game)); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentNullException) { logger.LogError(e, "Skipped the unreadable game {GameId}.", game.Id); }
        }
        _current = _games.Find(g => g.Id == saved.Current);
    }

    private static readonly TimeSpan PeerLifetime = TimeSpan.FromSeconds(8);
    // Long enough to notice a notification, open the game and answer.
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);
    // A peer that challenges and withdraws over and over does not get a notification for each.
    private static readonly TimeSpan ChallengeAlertInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SyncInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ContactLostAfter = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartGrace = TimeSpan.FromSeconds(10);
    private const int MaxPeers = 200, MaxIncoming = 10;

    private sealed class Peer
    {
        public required Guid Id { get; init; }
        public required string Name { get; set; }
        public required Uri Address { get; set; }
        public required string Status { get; set; }
        public DateTime LastSeen { get; set; }
        public DateTime AddressSeen { get; set; }
    }

    private sealed record Outgoing(ChallengeRequest Request, Guid PeerId, string PeerName, Uri Address, DateTime ExpiresAt);
    private sealed record Incoming(ChallengeRequest Request, Uri Address, DateTime ExpiresAt);

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Peer> _peers = [];
    private readonly HashSet<Uri> _manualAddresses = [];
    private readonly Dictionary<Guid, Incoming> _incoming = [];
    // All unfinished games, whether shown or not, and closed ones until the opponent has heard how they ended.
    private readonly List<PeerGame> _games = [];
    private Outgoing? _outgoing;
    private PeerGame? _current;
    // The open game pages by connection: whether the player is looking at the page, and at which network game.
    private readonly Dictionary<string, (bool Active, Guid? Game)> _pages = [];
    private readonly Dictionary<Guid, DateTime> _challengeAlerts = [];

    /// <summary>The peers this Smoke has heard from. The lobby is drawn from here, so a peer that has gone quiet is not offered.</summary>
    public PeerRegistry Peers => registry;

    /// <summary>Smoke keeps a peer id as text; the game wire and the saved games carry it as a Guid.</summary>
    public Guid Id => Key(profile.Id);

    public Announcement Announce(bool goodbye = false)
    {
        lock (_lock) return AnnounceLocked(goodbye);
    }

    /// <summary>Available without a game page open too: a challenge then arrives as a notification.</summary>
    private Announcement AnnounceLocked(bool goodbye = false) =>
        new(Protocol.App, Protocol.Version, Id, profile.Name, PeerServer.Port,
            goodbye ? PeerStatus.Offline : IsPlaying ? PeerStatus.Playing : PeerStatus.Available);

    /// <summary>A game whose opponent is offline waits in the background and doesn't stand in the way of another.</summary>
    private bool IsPlaying => _current is { Result: null } game && !IsOffline(game);

    private static bool IsOffline(PeerGame game) => DateTime.UtcNow - game.LastContact > ContactLostAfter;

    // ---- Views for the browser -------------------------------------------------------------------------

    public LanSnapshot Snapshot()
    {
        lock (_lock)
        {
            Refresh();
            return new LanSnapshot(
                [.. registry.Live().OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Id).Select(p =>
                {
                    // Away until the peer has answered a hello: discovery knows the peer, the game does not yet.
                    _peers.TryGetValue(Key(p.Id), out var known);
                    var address = AddressOf(p);
                    return new PeerView(Key(p.Id), known?.Name ?? p.Name,
                        address.Host + (p.Port == PeerServer.Port ? "" : $":{p.Port}"), known?.Status ?? PeerStatus.Away);
                })],
                [.. _incoming.Values.OrderBy(i => i.ExpiresAt).Select(i => new IncomingView(
                    i.Request.GameId, i.Request.From.Name, i.Request.ChallengerColor == "white" ? "black" : "white", i.Request.Game))],
                _outgoing is { } o ? new OutgoingView(o.Request.GameId, o.PeerId, o.PeerName) : null,
                _current is ChessPeerGame chess ? GameView.ForLan(chess, IsOffline(chess)) : null,
                _current is BattlePeerGame battle ? BattleView.ForLan(battle, IsOffline(battle)) : null,
                _current is FourPeerGame four ? FourView.ForLan(four, IsOffline(four)) : null,
                [.. _games.Where(x => !x.Closed).Select(x => new LanGameView(x.Id, x.Kind, x.OpponentName, x.MoveCount, x.MyTurn, !IsOffline(x), x.Result is not null))],
                IsPlaying);
        }
    }

    /// <summary>A game page opened. It counts as looked at once it says so with <see cref="PageLookedAt"/>.</summary>
    public void PageOpened(string connection) { lock (_lock) _pages[connection] = default; signal.Notify(); }
    public void PageClosed(string connection) { lock (_lock) _pages.Remove(connection); }

    /// <param name="active">Whether the page is visible and has the focus.</param>
    /// <param name="game">The network game on its board, if any.</param>
    public void PageLookedAt(string connection, bool active, Guid? game)
    {
        // A late message of a page that is gone must not bring it back.
        lock (_lock) if (_pages.ContainsKey(connection)) _pages[connection] = (active, game);
    }

    // ---- Notifications ---------------------------------------------------------------------------------

    private sealed record Alert(string Title, string Body, string Route);

    private bool IsLookedAt(PeerGame game) => _pages.Values.Any(p => p.Active && p.Game == game.Id);

    /// <summary>The page of a game. Its lobby opens the network game that the link names.</summary>
    private static string RouteOf(PeerGame game) => $"/{game.Kind}?game={game.Id}";

    /// <summary>Called outside the lock: a notification is written to disk.</summary>
    private void Show(Alert? alert)
    {
        if (alert is not null) alerts.Show(alert.Title, alert.Body, alert.Route);
    }

    /// <summary>
    /// Takes in what the opponent sent, under the lock. The alert is set when that made it the player's turn in a game
    /// they are not looking at; the same turn never gives a second one.
    /// </summary>
    private bool MergeLocked(PeerGame game, GameSync sync, out bool changed, out Alert? alert)
    {
        var wasMyTurn = game.MyTurn;
        var merged = game.Merge(sync, out changed);
        alert = merged && !wasMyTurn && game.MyTurn && !game.Closed && !IsLookedAt(game)
            ? new Alert($"Your turn in {GameKind.NameOf(game.Kind)}", $"{game.OpponentName} is waiting for you.", RouteOf(game))
            : null;
        return merged;
    }

    // ---- Discovery -------------------------------------------------------------------------------------

    /// <summary>
    /// Smoke's discovery owns the list of peers, so this only brings our own picture in line with it: a peer it
    /// has heard from is in the lobby, away until it answers a hello, and reached at the address it was heard on.
    /// Called under the lock.
    /// </summary>
    private void Refresh()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in registry.Live())
        {
            var id = Key(entry.Id);
            var address = AddressOf(entry);
            if (!_peers.TryGetValue(id, out var peer))
            {
                if (_peers.Count >= MaxPeers) continue;
                _peers[id] = peer = new Peer { Id = id, Name = entry.Name, Address = address, Status = PeerStatus.Away, LastSeen = now, AddressSeen = now };
            }
            else if (peer.Address != address && now - peer.AddressSeen > PeerLifetime)
            {
                // A computer with several network cards is heard on each; stay with one until it goes quiet.
                (peer.Address, peer.AddressSeen) = (address, now);
            }
            MoveGames(id, address);
        }
    }

    /// <summary>Records what a peer says about itself, from the announcement it answered our hello with.</summary>
    public bool Seen(Announcement a)
    {
        if (a.App != Protocol.App || a.Version != Protocol.Version || a.Id == Id) return false;
        // A peer Smoke has not heard from is not in the lobby, and the address to reach it on is Smoke's, not ours to guess.
        if (registry.Find(a.Id.ToString("N")) is not { } entry) return false;
        bool isNew = false, changed;
        lock (_lock)
        {
            if (a.Status == PeerStatus.Offline)
            {
                changed = _peers.Remove(a.Id);
                changed |= _incoming.Values.Where(i => i.Request.From.Id == a.Id).ToList().Count(i => _incoming.Remove(i.Request.GameId)) > 0;
            }
            else
            {
                var now = DateTime.UtcNow;
                var name = Protocol.CleanName(a.Name);
                var status = a.Status is PeerStatus.Available or PeerStatus.Playing ? a.Status : PeerStatus.Away;
                if (!_peers.TryGetValue(a.Id, out var peer))
                {
                    if (_peers.Count >= MaxPeers) return false;
                    var address = AddressOf(entry);
                    peer = new Peer { Id = a.Id, Name = name, Address = address, Status = status, AddressSeen = now };
                    _peers.Add(a.Id, peer);
                    MoveGames(a.Id, address);
                    isNew = changed = true;
                }
                else
                {
                    changed = peer.Name != name || peer.Status != status;
                    (peer.Name, peer.Status) = (name, status);
                }
                peer.LastSeen = now;
            }
        }
        if (changed) signal.Notify();
        return isNew;
    }

    /// <summary>An opponent may come back with a different address than the one saved with the game.</summary>
    private void MoveGames(Guid opponentId, Uri address)
    {
        var moved = _games.Where(g => g.OpponentId == opponentId && g.OpponentAddress != address).ToList();
        if (moved.Count == 0) return;
        foreach (var game in moved) game.OpponentAddress = address;
        Save();
    }

    /// <summary>Our status to every peer on the list. Discovery is Smoke's, so this is how a change of status reaches the network.</summary>
    public async Task AnnounceToPeersAsync()
    {
        // Every hello waits up to five seconds for an answer, so they go at once: one slow peer would otherwise
        // hold up the announce loop far past its own interval.
        await Task.WhenAll(registry.Live().Select(peer => HelloAsync(AddressOf(peer))));
    }

    /// <summary>For networks that block broadcasts: contacts a computer by address and keeps checking on it.</summary>
    public async Task<string?> AddPeerAsync(string text)
    {
        text = text.Trim();
        if (text.Length is 0 or > 200 || text.Contains('/') || !Uri.TryCreate($"http://{text}", UriKind.Absolute, out var parsed) || parsed.UserInfo.Length > 0)
            return "Enter an address such as 192.168.1.20.";
        var hasPort = text.LastIndexOf(':') > text.LastIndexOf(']') && text.Contains(':');
        var address = new UriBuilder("http", parsed.Host, hasPort ? parsed.Port : PeerServer.Port).Uri;
        if (!await HelloAsync(address, remember: true)) return $"No Smoke player answered at {text}. Is the app running there, and allowed through its firewall?";
        lock (_lock) if (_manualAddresses.Count < MaxPeers) _manualAddresses.Add(address);
        return null;
    }

    /// <param name="remember">Only for an address somebody typed: it is put on the peer list, because discovery
    /// never hears that computer. A peer that answers a hello cannot write itself onto the list, or rename a peer
    /// discovery already found - Smoke keeps that list for chat and the Minesweeper races too.</param>
    private async Task<bool> HelloAsync(Uri address, bool remember = false)
    {
        var response = await client.HelloAsync(address, Announce());
        if (response.Body is not { } a || a.App != Protocol.App || a.Version != Protocol.Version || a.Id == Id) return false;
        if (remember) registry.Seen(a.Id.ToString("N"), Protocol.CleanName(a.Name), HostOf(address), address.Port);
        Seen(a);
        return true;
    }

    // ---- Actions of the local player -------------------------------------------------------------------

    public void Rename(string name) { profile.Rename(name); Changed(); }

    public async Task<string?> ChallengeAsync(Guid peerId, string kind, string color)
    {
        Outgoing outgoing;
        lock (_lock)
        {
            Refresh();
            if (!GameKind.IsKnown(kind)) return "That game doesn't exist.";
            if (IsPlaying) return "Finish your current game first.";
            if (_outgoing is not null) return "You already have an open challenge.";
            if (!_peers.TryGetValue(peerId, out var peer)) return "That player is no longer online.";
            if (color is not ("white" or "black")) color = RandomNumberGenerator.GetInt32(2) == 0 ? "white" : "black";
            var request = new ChallengeRequest(Guid.NewGuid(), Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), AnnounceLocked(), color, kind);
            _outgoing = outgoing = new Outgoing(request, peerId, peer.Name, peer.Address, DateTime.UtcNow + ChallengeLifetime);
        }
        signal.Notify();
        var response = await client.ChallengeAsync(outgoing.Address, outgoing.Request);
        if (response.Ok) return null;
        lock (_lock)
        {
            // It may have been accepted or withdrawn while we waited.
            if (_outgoing != outgoing) return null;
            _outgoing = null;
        }
        signal.Notify();
        return response.StatusCode == HttpStatusCode.Conflict
            ? $"{outgoing.PeerName} can't take a challenge right now."
            : $"Couldn't reach {outgoing.PeerName}.";
    }

    public async Task CancelChallengeAsync()
    {
        Outgoing? outgoing;
        lock (_lock) (outgoing, _outgoing) = (_outgoing, null);
        if (outgoing is null) return;
        signal.Notify();
        await client.CancelAsync(outgoing.Address, new ChallengeCancel(outgoing.Request.GameId, outgoing.Request.Token));
    }

    public async Task<string?> AnswerChallengeAsync(Guid gameId, bool accept)
    {
        Incoming? incoming;
        lock (_lock)
        {
            if (accept && IsPlaying) return "Finish your current game first.";
            if (!_incoming.Remove(gameId, out incoming)) return accept ? "That challenge is no longer open." : null;
        }
        signal.Notify();
        // Withdrawn first, so that nobody can accept it while we are starting this game.
        if (accept) await CancelChallengeAsync();

        var request = incoming.Request;
        var response = await client.ReplyAsync(incoming.Address, new ChallengeReply(gameId, request.Token, accept));
        if (!accept) return null;
        if (!response.Ok) return response.StatusCode is null ? $"Couldn't reach {request.From.Name}." : $"{request.From.Name} is no longer waiting for this game.";
        lock (_lock)
        {
            if (IsPlaying) return "Finish your current game first.";
            StartGame(PeerGame.Create(request.Game, gameId, request.Token, request.ChallengerColor == "black", request.From.Id, request.From.Name, incoming.Address));
        }
        Changed();
        return null;
    }

    public string? Move(string uci) => Act<ChessPeerGame>(g => g.Move(uci), "That move isn't possible.");
    public string? Resign() => Act<PeerGame>(g => g.Resign(), "The game is already over.");
    public string? OfferDraw() => Act<ChessPeerGame>(g => g.OfferDraw(), "You can't offer a draw right now.");
    public string? AnswerDraw(bool accept) => Act<ChessPeerGame>(g => g.AnswerDraw(accept), "There is no open draw offer.");
    public string? PlaceFleet(Ship[] fleet) => Act<BattlePeerGame>(g => g.Place(fleet), "The ships can't be placed like that.");
    public string? Drop(int column) => Act<FourPeerGame>(g => g.Drop(column), "You can't drop a disc there now.");
    public string? Shoot(int cell) => Act<BattlePeerGame>(g => g.Shoot(cell), "You can't fire there now.");

    /// <summary>Puts one of the unfinished games on the board. The one shown before stays in the list.</summary>
    public string? OpenGame(Guid gameId)
    {
        lock (_lock)
        {
            if (_games.Find(g => g.Id == gameId && !g.Closed) is not { } game) return "That game no longer exists.";
            _current = game;
            Save();
        }
        Changed();
        return null;
    }

    /// <summary>Closes the board. An unfinished game is resigned, or abandoned when the opponent is unreachable.</summary>
    public void LeaveGame()
    {
        lock (_lock)
        {
            if (_current is not { } game) return;
            if (game.Result is null && IsOffline(game)) { game.Abandon(); _games.Remove(game); }
            else game.Resign();
            game.Closed = true;
            _current = null;
            Save();
        }
        Changed();
        SyncGames();
    }

    private string? Act<T>(Func<T, bool> action, string error) where T : PeerGame
    {
        lock (_lock)
        {
            if (_current is not T game) return "There is no such game in progress.";
            if (!action(game)) return error;
            Save();
        }
        Changed();
        SyncGames();
        return null;
    }

    // ---- Messages from other computers -----------------------------------------------------------------

    /// <param name="from">The address the sender is reached on, which <see cref="GamesFeature"/> resolves from the peer registry.</param>
    public HttpStatusCode OnChallenge(ChallengeRequest request, Uri from)
    {
        if (request.From is not { } sender || request.GameId == Guid.Empty || request.Token is not { Length: >= 16 and <= 64 }
            || request.ChallengerColor is not ("white" or "black") || !GameKind.IsKnown(request.Game) || sender.App != Protocol.App || sender.Version != Protocol.Version
            || sender.Id == Id || sender.Port is < 1 or > 65535) return HttpStatusCode.BadRequest;
        Alert? alert = null;
        lock (_lock)
        {
            if (IsPlaying) return HttpStatusCode.Conflict;
            foreach (var old in _incoming.Values.Where(i => i.Request.From.Id == sender.Id).ToList()) _incoming.Remove(old.Request.GameId);
            if (_incoming.Count >= MaxIncoming) return HttpStatusCode.Conflict;
            request = request with { From = sender with { Name = Protocol.CleanName(sender.Name) } };
            var now = DateTime.UtcNow;
            _incoming[request.GameId] = new Incoming(request, from, now + ChallengeLifetime);
            // Every game page shows the challenge, so one that is looked at is enough.
            if (!_pages.Values.Any(p => p.Active) && !(_challengeAlerts.TryGetValue(sender.Id, out var last) && now - last < ChallengeAlertInterval))
            {
                foreach (var old in _challengeAlerts.Where(a => now - a.Value >= ChallengeAlertInterval).ToList()) _challengeAlerts.Remove(old.Key);
                _challengeAlerts[sender.Id] = now;
                alert = new Alert($"{request.From.Name} challenges you", $"A game of {GameKind.NameOf(request.Game)}. Click to answer.", $"/{request.Game}");
            }
        }
        signal.Notify();
        Show(alert);
        return HttpStatusCode.OK;
    }

    public HttpStatusCode OnReply(ChallengeReply reply)
    {
        Alert? alert = null;
        lock (_lock)
        {
            if (_outgoing is not { } outgoing || outgoing.Request.GameId != reply.GameId || !SameToken(outgoing.Request.Token, reply.Token))
                return HttpStatusCode.NotFound;
            _outgoing = null;
            if (!reply.Accepted) signal.Notice($"{outgoing.PeerName} declined your challenge.");
            else if (IsPlaying) return HttpStatusCode.Conflict;
            else
            {
                var game = PeerGame.Create(outgoing.Request.Game, reply.GameId, reply.Token, outgoing.Request.ChallengerColor == "white", outgoing.PeerId, outgoing.PeerName, outgoing.Address);
                StartGame(game);
                // A page that is looked at opens the game by itself.
                if (!_pages.Values.Any(p => p.Active))
                    alert = new Alert($"{game.OpponentName} accepted your challenge", $"{GameKind.NameOf(game.Kind)}{(game.MyTurn ? ": it is your turn." : " has started.")}", RouteOf(game));
            }
        }
        Changed();
        Show(alert);
        return HttpStatusCode.OK;
    }

    public HttpStatusCode OnCancel(ChallengeCancel cancel)
    {
        lock (_lock)
        {
            if (!_incoming.TryGetValue(cancel.GameId, out var incoming) || !SameToken(incoming.Request.Token, cancel.Token)) return HttpStatusCode.NotFound;
            _incoming.Remove(cancel.GameId);
            signal.Notice($"{incoming.Request.From.Name} withdrew their challenge.");
        }
        signal.Notify();
        return HttpStatusCode.OK;
    }

    public (HttpStatusCode Status, GameSync? Body) OnSync(GameSync sync)
    {
        GameSync reply;
        bool changed;
        Alert? alert;
        lock (_lock)
        {
            var game = _games.Find(g => g.Id == sync.GameId);
            if (game is null || !SameToken(game.Token, sync.Token)) return (HttpStatusCode.NotFound, null);
            if (!MergeLocked(game, sync, out changed, out alert)) return (HttpStatusCode.Conflict, null);
            if (changed) Save();
            changed |= IsOffline(game);
            game.LastContact = DateTime.UtcNow;
            reply = game.ToSync();
        }
        if (changed) Changed();
        Show(alert);
        return (HttpStatusCode.OK, reply);
    }

    // ---- Housekeeping ----------------------------------------------------------------------------------

    /// <summary>Called about once a second.</summary>
    public void Tick()
    {
        var now = DateTime.UtcNow;
        var changed = false;
        Uri[] hellos;
        lock (_lock)
        {
            Refresh();
            foreach (var peer in _peers.Values.Where(p => now - p.LastSeen > PeerLifetime).ToList()) changed |= _peers.Remove(peer.Id);
            foreach (var old in _incoming.Values.Where(i => i.ExpiresAt < now).ToList()) changed |= _incoming.Remove(old.Request.GameId);
            if (_outgoing is { } outgoing && outgoing.ExpiresAt < now)
            {
                _outgoing = null;
                signal.Notice($"{outgoing.PeerName} didn't answer your challenge.");
                changed = true;
            }
            // Going offline is the one change that nothing but the passing of time brings about.
            foreach (var game in _games.Where(g => g.ShownOffline != IsOffline(g))) (game.ShownOffline, changed) = (!game.ShownOffline, true);
            _games.RemoveAll(x => x.Closed && (x.AcknowledgedVersion == x.Version || now - x.LastContact > TimeSpan.FromMinutes(1)));
            hellos = [.. _manualAddresses];
        }
        if (changed) Changed();
        SyncGames();
        if (now.Second % 3 == 0) foreach (var address in hellos) _ = HelloAsync(address);
    }

    private void SyncGames()
    {
        List<(PeerGame Game, GameSync Sync, int Version, Uri Address)> due = [];
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            foreach (var game in _games)
            {
                var pending = game.AcknowledgedVersion != game.Version;
                var rested = now - game.LastSyncStarted >= SyncInterval;
                if (game.Syncing || !(IsOffline(game) ? rested && (pending || game.Result is null) : pending || (rested && game.Result is null))) continue;
                game.Syncing = true;
                game.LastSyncStarted = now;
                due.Add((game, game.ToSync(), game.Version, game.OpponentAddress));
            }
        }
        foreach (var item in due) _ = SyncAsync(item.Game, item.Sync, item.Version, item.Address);
    }

    private async Task SyncAsync(PeerGame game, GameSync sync, int version, Uri address)
    {
        var response = await client.SyncAsync(address, sync);
        bool again = false, changed = false, identify;
        Alert? alert = null;
        lock (_lock)
        {
            game.Syncing = false;
            // Right after the start, the opponent may still be setting up their board. Other errors may pass too.
            var starting = game.AcknowledgedVersion == 0 && DateTime.UtcNow - game.StartedAt < StartGrace;
            // While the opponent was away, their address may have passed to another computer, which knows nothing of our game.
            var known = _peers.TryGetValue(game.OpponentId, out var opponent) && opponent.Address == address;
            var gone = response.StatusCode == HttpStatusCode.NotFound && !starting && known;
            identify = response.StatusCode == HttpStatusCode.NotFound && !known;
            if (response is { Ok: true, Body: not null } && MergeLocked(game, response.Body, out changed, out alert))
            {
                changed |= IsOffline(game);
                game.LastContact = DateTime.UtcNow;
                game.AcknowledgedVersion = version;
                Save();
                again = version != game.Version;
            }
            else if (gone || response.StatusCode == HttpStatusCode.Conflict || response is { Ok: true, Body: not null })
            {
                // The opponent answered but no longer has this game, or our records contradict each other.
                logger.LogWarning("Game {GameId} ended: the opponent answered {Status}.", game.Id, response.StatusCode);
                changed = game.Result is null;
                game.Abandon();
                game.AcknowledgedVersion = game.Version;
                Save();
            }
        }
        if (changed) Changed();
        Show(alert);
        if (again) SyncGames();
        if (identify) await HelloAsync(address);
    }
    private void StartGame(PeerGame game)
    {
        if (_current is { Result: not null }) _current.Closed = true;
        _games.Add(game);
        _current = game;
        _outgoing = null;
        _incoming.Clear();
        Save();
    }
    private string? _lastSaved;
    /// <summary>Called under the lock. Finished games are kept only until both players have seen the result.</summary>
    private void Save()
    {
        var games = _games.Where(g => !g.Closed && !(g.Result is not null && (g == _current || g.Abandoned) && g.AcknowledgedVersion == g.Version)).ToArray();
        var saved = new SavedGames(_current?.Id, [.. games.Select(g => g.ToSaved())]);
        // The regular exchange with opponents mostly brings nothing new, and then the disk can rest.
        var text = JsonSerializer.Serialize(saved);
        if (text == _lastSaved) return;
        _lastSaved = text;
        store.Save(StoreName, saved);
    }
    /// <summary>Redraws the browser and tells the network at once, since our status may have changed.</summary>
    private void Changed()
    {
        signal.Notify();
        signal.RequestAnnouncement();
    }
    private static bool SameToken(string expected, string? actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual ?? ""));
    /// <summary>The address a peer is reached on: what Smoke's discovery heard, on the port its peer listener uses.</summary>
    public static Uri AddressOf(PeerInfo peer) => AddressOf(peer.Address, peer.Port);
    private static Uri AddressOf(string address, int port) => new UriBuilder("http", address, port).Uri;
    /// <summary>An IPv6 literal comes back from a Uri in brackets; the registry stores it without them.</summary>
    private static string HostOf(Uri address) => address.Host.Trim('[', ']');
    /// <summary>Smoke keeps a peer id as text; the game wire and the saved games carry it as a Guid.</summary>
    private static Guid Key(string id) => Guid.TryParse(id, out var parsed) ? parsed : Guid.Empty;
}
