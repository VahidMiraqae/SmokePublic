using System.Text.Json;
using Smoke.Data;
using Smoke.Services;

namespace Smoke.Peers;

/// <summary>
/// Minesweeper races between peers. Kinds: "game.open" (host announces a race), "game.join" (peer asks to join),
/// "game.start" (host sends the seed to the joined peers), "game.close" (host withdraws an announcement),
/// "game.progress" (a player reports cleared cells, mine hits and score to the others in the race).
/// The host's Smoke is the authority: it runs the join window, picks the seed and starts the race.
/// </summary>
public sealed class GameFeature : IPeerFeature
{
    public const string OpenKind = "game.open";
    public const string JoinKind = "game.join";
    public const string StartKind = "game.start";
    public const string CloseKind = "game.close";
    public const string ProgressKind = "game.progress";
    public static readonly TimeSpan JoinWindow = TimeSpan.FromSeconds(60);
    public static readonly string[] Difficulties = { "easy", "medium", "hard" };

    public sealed record Player(string Id, string Name);
    public sealed record OpenRace(string Id, string HostId, string HostName, string Difficulty, DateTime JoinUntilUtc);
    // Failed: the player hit too many mines and is out of the race.
    public sealed record PlayerProgress(int Revealed, int Safe, int Hits, bool Finished, long ElapsedMs, long Score, bool Failed = false);

    // The race this Smoke plays, as host or as a joined peer. Progress holds what each player last reported.
    public sealed class Race
    {
        public required string LobbyId { get; init; }
        public required string HostId { get; init; }
        public required string HostName { get; init; }
        public required string Difficulty { get; init; }
        public required int Seed { get; init; }
        public required IReadOnlyList<Player> Players { get; init; }
        public Dictionary<string, PlayerProgress> Progress { get; } = new();
        // Set when any player completes the board. The race is over for everyone.
        public bool Ended { get; set; }
    }

    // A race this Smoke hosts while its join window is open.
    private sealed class Hosting
    {
        public required string Id { get; init; }
        public required string Difficulty { get; init; }
        public required DateTime JoinUntilUtc { get; init; }
        public List<Player> Joined { get; } = new();
        // The peers this race was announced to. Only they hear about it opening, closing or starting.
        public HashSet<string> Invited { get; } = new();
        public CancellationTokenSource Timer { get; } = new();
    }

    private readonly PeerIdentity _identity;
    private readonly PeerRegistry _registry;
    private readonly object _lock = new();
    private readonly Dictionary<string, OpenRace> _open = new();
    private Hosting? _hosting;
    private OpenRace? _joined;
    private Race? _race;

    public GameFeature(PeerIdentity identity, PeerRegistry registry)
    {
        _identity = identity;
        _registry = registry;
    }

    public string Prefix => "game";

    public Task HandleAsync(PeerEnvelope envelope)
    {
        lock (_lock)
        {
            switch (envelope.Kind)
            {
                case OpenKind: OnOpen(envelope); break;
                case CloseKind: OnClose(envelope); break;
                case JoinKind: OnJoin(envelope); break;
                case StartKind: OnStart(envelope); break;
                case ProgressKind: OnProgress(envelope); break;
                default: throw new ArgumentException($"Unknown game message {envelope.Kind}.");
            }
        }
        return Task.CompletedTask;
    }

    /// <summary>Snapshot for the Game page. Expired announcements are left out.</summary>
    public object State()
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            var open = _open.Values.Where(r => r.JoinUntilUtc > now).Select(r => new
            {
                r.Id, r.HostId, r.HostName, r.Difficulty, r.JoinUntilUtc,
            }).ToList();
            return new
            {
                self = new { id = _identity.Id, name = _identity.Name },
                hosting = _hosting is null ? null : new
                {
                    id = _hosting.Id,
                    difficulty = _hosting.Difficulty,
                    joinUntilUtc = _hosting.JoinUntilUtc,
                    players = _hosting.Joined.Select(p => new { p.Id, p.Name }).ToList(),
                    invited = _hosting.Invited.ToList(),
                },
                joinedLobbyId = _joined?.Id,
                open,
                race = _race is null ? null : new
                {
                    lobbyId = _race.LobbyId,
                    hostId = _race.HostId,
                    hostName = _race.HostName,
                    difficulty = _race.Difficulty,
                    seed = _race.Seed,
                    ended = _race.Ended,
                    players = _race.Players.Select(p => new { p.Id, p.Name, progress = _race.Progress.TryGetValue(p.Id, out var pr) ? pr : null }).ToList(),
                },
            };
        }
    }

    /// <summary>Opens a race. Nobody hears about it until the host notifies a peer with <see cref="NotifyAsync"/>. Starts by itself when the join window ends.</summary>
    public void Create(string difficulty)
    {
        if (!Difficulties.Contains(difficulty)) throw new ArgumentException("Pick easy, medium or hard.");
        Hosting hosting;
        lock (_lock)
        {
            if (_hosting is not null) throw new InvalidOperationException("You already have a race open.");
            if (_race is not null) throw new InvalidOperationException("Leave your current race first.");
            hosting = new Hosting
            {
                Id = Guid.NewGuid().ToString("N"),
                Difficulty = difficulty,
                JoinUntilUtc = DateTime.UtcNow + JoinWindow,
            };
            _hosting = hosting;
        }

        _ = RunJoinWindowAsync(hosting);
    }

    /// <summary>Announces the open race to one online peer. The host does this per peer, from its peer list.</summary>
    public async Task NotifyAsync(string peerId)
    {
        Hosting hosting;
        lock (_lock)
        {
            if (_hosting is null || _hosting.JoinUntilUtc <= DateTime.UtcNow) throw new InvalidOperationException("You have no race open.");
            if (peerId == _identity.Id) throw new ArgumentException("You cannot notify yourself.");
            if (_hosting.Invited.Contains(peerId)) throw new InvalidOperationException("That peer was already notified.");
            hosting = _hosting;
        }

        var peer = _registry.Find(peerId) ?? throw new KeyNotFoundException("That peer is not online.");
        var error = await PeerClient.SendAsync(peer, Envelope(OpenKind, new
        {
            lobbyId = hosting.Id,
            difficulty = hosting.Difficulty,
            joinUntilUtc = hosting.JoinUntilUtc,
        }));
        if (error is not null) throw new InvalidOperationException(error);

        lock (_lock)
        {
            if (_hosting == hosting) hosting.Invited.Add(peerId);
        }
    }

    /// <summary>The host starts now instead of waiting for the join window to end.</summary>
    public async Task StartNowAsync()
    {
        string id;
        lock (_lock)
        {
            if (_hosting is null) throw new InvalidOperationException("You have no race open.");
            id = _hosting.Id;
        }
        await LaunchAsync(id, manual: true);
    }

    /// <summary>The host withdraws its open race before it starts. Peers that joined see it close.</summary>
    public async Task CancelAsync()
    {
        string id;
        List<string> invited;
        lock (_lock)
        {
            if (_hosting is null) throw new InvalidOperationException("You have no race open.");
            id = _hosting.Id;
            invited = _hosting.Invited.ToList();
            _hosting.Timer.Cancel();
            _hosting = null;
        }
        await SendToAsync(invited, CloseKind, new { lobbyId = id });
    }

    /// <summary>Asks the host to let this Smoke into an open race.</summary>
    public async Task JoinAsync(string lobbyId)
    {
        OpenRace race;
        lock (_lock)
        {
            if (!_open.TryGetValue(lobbyId, out race!) || race.JoinUntilUtc <= DateTime.UtcNow)
                throw new InvalidOperationException("That race is no longer open.");
            if (race.HostId == _identity.Id) throw new InvalidOperationException("You cannot join your own race.");
            if (_joined is not null) throw new InvalidOperationException("You already joined a race.");
            if (_race is not null) throw new InvalidOperationException("Leave your current race first.");
        }

        var peer = _registry.Find(race.HostId) ?? throw new KeyNotFoundException("The host is not online.");
        var error = await PeerClient.SendAsync(peer, Envelope(JoinKind, new { lobbyId }));
        if (error is not null) throw new InvalidOperationException(error);

        lock (_lock) _joined = race;
    }

    private async Task RunJoinWindowAsync(Hosting hosting)
    {
        try
        {
            await Task.Delay(JoinWindow, hosting.Timer.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        bool empty;
        lock (_lock)
        {
            if (_hosting != hosting) return;
            empty = hosting.Joined.Count == 0;
            if (empty) _hosting = null;
        }

        if (empty) await SendToAsync(hosting.Invited.ToList(), CloseKind, new { lobbyId = hosting.Id });
        else await LaunchAsync(hosting.Id, manual: false);
    }

    // Host side: sends the seed to every joined peer that answers, then the race is on.
    private async Task LaunchAsync(string lobbyId, bool manual)
    {
        Hosting hosting;
        int seed = Random.Shared.Next();
        lock (_lock)
        {
            if (_hosting is null || _hosting.Id != lobbyId) return;
            hosting = _hosting;
            _hosting = null;
            hosting.Timer.Cancel();
        }

        var reachable = new List<Player>();
        foreach (var player in hosting.Joined)
        {
            var peer = _registry.Find(player.Id);
            if (peer is null) continue;
            var error = await PeerClient.SendAsync(peer, Envelope(StartKind, new
            {
                lobbyId,
                seed,
                difficulty = hosting.Difficulty,
                players = new List<Player> { new(_identity.Id, _identity.Name) }.Concat(hosting.Joined).ToList(),
            }));
            if (error is null) reachable.Add(player);
        }

        // The join window ended and nobody could be reached: withdraw the race. A host who presses Start now may race alone.
        if (!manual && reachable.Count == 0)
        {
            await SendToAsync(hosting.Invited.ToList(), CloseKind, new { lobbyId });
            return;
        }

        lock (_lock)
        {
            var players = new List<Player> { new(_identity.Id, _identity.Name) };
            players.AddRange(reachable);
            _race = new Race
            {
                LobbyId = lobbyId, HostId = _identity.Id, HostName = _identity.Name,
                Difficulty = hosting.Difficulty, Seed = seed, Players = players,
            };
        }
        await SendToAsync(hosting.Invited.ToList(), CloseKind, new { lobbyId });
    }

    private void OnOpen(PeerEnvelope e)
    {
        var p = e.Payload;
        var difficulty = Str(p, "difficulty");
        if (!Difficulties.Contains(difficulty)) throw new ArgumentException("Unknown difficulty.");
        var id = Str(p, "lobbyId");
        _open[id] = new OpenRace(id, e.From, e.FromName, difficulty, p.GetProperty("joinUntilUtc").GetDateTime());

        // Tell this peer a race is open, like a message: a Windows toast that opens the Minesweeper page when clicked.
        try
        {
            var title = $"{e.FromName} opened a {difficulty} race";
            var body = "Join within the join window to play Minesweeper together.";
            var messageId = ToastStore.Save(title, body, "/game");
            NotificationLog.Add(title, body);
            ToastService.Show(title, body, messageId);
        }
        catch
        {
            // A failed toast must not fail the race announcement.
        }
    }

    private void OnClose(PeerEnvelope e)
    {
        var id = Str(e.Payload, "lobbyId");
        if (_open.TryGetValue(id, out var race) && race.HostId == e.From) _open.Remove(id);
        if (_joined is not null && _joined.Id == id && _joined.HostId == e.From) _joined = null;
    }

    private void OnJoin(PeerEnvelope e)
    {
        var id = Str(e.Payload, "lobbyId");
        if (_hosting is null || _hosting.Id != id || _hosting.JoinUntilUtc <= DateTime.UtcNow)
            throw new ArgumentException("That race is no longer open.");
        if (!_hosting.Joined.Any(p => p.Id == e.From)) _hosting.Joined.Add(new Player(e.From, e.FromName));
    }

    private void OnStart(PeerEnvelope e)
    {
        var p = e.Payload;
        var id = Str(p, "lobbyId");
        if (_joined is null || _joined.Id != id || _joined.HostId != e.From)
            throw new ArgumentException("You did not join that race.");
        var difficulty = Str(p, "difficulty");
        if (!Difficulties.Contains(difficulty)) throw new ArgumentException("Unknown difficulty.");
        var seed = p.GetProperty("seed").GetInt32();
        var players = p.GetProperty("players").EnumerateArray()
            .Select(x => new Player(Str(x, "id"), Str(x, "name"))).ToList();

        _race = new Race
        {
            LobbyId = id, HostId = e.From, HostName = e.FromName,
            Difficulty = difficulty, Seed = seed, Players = players,
        };
        _joined = null;
        _open.Remove(id);
    }

    /// <summary>Stores this player's progress and sends it to the other players in the race.</summary>
    public async Task ReportProgressAsync(PlayerProgress report)
    {
        Race race;
        List<Player> others;
        lock (_lock)
        {
            if (_race is null) throw new InvalidOperationException("You are not in a race.");
            race = _race;
            race.Progress[_identity.Id] = report;
            UpdateEnded(race);
            others = race.Players.Where(p => p.Id != _identity.Id).ToList();
        }

        foreach (var other in others)
        {
            var peer = _registry.Find(other.Id);
            if (peer is null) continue;
            await PeerClient.SendAsync(peer, Envelope(ProgressKind, new
            {
                lobbyId = race.LobbyId,
                revealed = report.Revealed,
                safe = report.Safe,
                hits = report.Hits,
                finished = report.Finished,
                elapsedMs = report.ElapsedMs,
                score = report.Score,
                failed = report.Failed,
            }));
        }
    }

    // The race is over when every player has finished or is out. Until then, a finished player waits for the others.
    private static void UpdateEnded(Race race)
    {
        race.Ended = race.Players.All(p => race.Progress.TryGetValue(p.Id, out var pr) && (pr.Finished || pr.Failed));
    }

    /// <summary>Leaves the current race so another one can be opened or joined.</summary>
    public void DismissRace()
    {
        lock (_lock) _race = null;
    }

    private void OnProgress(PeerEnvelope e)
    {
        var p = e.Payload;
        var id = Str(p, "lobbyId");
        if (_race is null || _race.LobbyId != id || !_race.Players.Any(x => x.Id == e.From))
            throw new ArgumentException("You are not in that race.");
        var report = new PlayerProgress(
            p.GetProperty("revealed").GetInt32(),
            p.GetProperty("safe").GetInt32(),
            p.GetProperty("hits").GetInt32(),
            p.GetProperty("finished").GetBoolean(),
            p.GetProperty("elapsedMs").GetInt64(),
            p.GetProperty("score").GetInt64(),
            p.TryGetProperty("failed", out var failed) && failed.GetBoolean());
        _race.Progress[e.From] = report;
        UpdateEnded(_race);
    }

    private async Task SendToAsync(IEnumerable<string> peerIds, string kind, object payload)
    {
        foreach (var id in peerIds)
        {
            var peer = _registry.Find(id);
            if (peer is not null) await PeerClient.SendAsync(peer, Envelope(kind, payload));
        }
    }

    private PeerEnvelope Envelope(string kind, object payload) =>
        new(Guid.NewGuid().ToString("N"), kind, _identity.Id, _identity.Name, DateTime.UtcNow,
            JsonSerializer.SerializeToElement(payload, PeerProtocol.JsonOptions));

    private static string Str(JsonElement p, string name) =>
        p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!
            : throw new ArgumentException($"Missing {name}.");
}
