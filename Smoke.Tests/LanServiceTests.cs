using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Smoke.Games.Lan;
using Smoke.Games.Web;
using Smoke.Peers;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

/// <summary>Two services wired together in memory, so that the timing of messages can be controlled.</summary>
public sealed class LanServiceTests : IDisposable
{
    private sealed class Wire : IPeerClient
    {
        public readonly Dictionary<int, LanService> Nodes = [];
        // The port each node is reached on, so that what one node sends can be routed back to it.
        public readonly Dictionary<Guid, int> Ports = [];
        public Action AfterReply = () => { };
        public HttpStatusCode? SyncFailure;

        private static Task<PeerResponse<T>> Answer<T>(HttpStatusCode? status, T? body = default) => Task.FromResult(new PeerResponse<T>(status, body));

        /// <summary>Where a node answers, so that a message it sent comes back to it.</summary>
        private static Uri At(int port) => new UriBuilder("http", "127.0.0.1", port).Uri;

        public Task<PeerResponse<Announcement>> HelloAsync(Uri peer, Announcement me) =>
            Nodes.TryGetValue(peer.Port, out var node) ? Answer(HttpStatusCode.OK, node.Announce()) : Answer<Announcement>(null);
        public Task<PeerResponse<object>> ChallengeAsync(Uri peer, ChallengeRequest r) =>
            Answer<object>(Nodes[peer.Port].OnChallenge(r, At(Ports[r.From.Id])));
        public Task<PeerResponse<object>> CancelAsync(Uri peer, ChallengeCancel c) => Answer<object>(Nodes[peer.Port].OnCancel(c));

        public Task<PeerResponse<object>> ReplyAsync(Uri peer, ChallengeReply r)
        {
            var status = Nodes[peer.Port].OnReply(r);
            AfterReply();
            return Answer<object>(status);
        }

        public Task<PeerResponse<GameSync>> SyncAsync(Uri peer, GameSync sync)
        {
            if (SyncFailure is { } failure) return Answer<GameSync>(failure);
            if (!Nodes.TryGetValue(peer.Port, out var node)) return Answer<GameSync>(null);
            var (status, body) = node.OnSync(sync);
            return Answer(status, body);
        }
    }

    /// <summary>The notifications each node would have shown.</summary>
    private sealed class Alerts : IGameAlerts
    {
        public readonly List<(string Title, string Route)> Shown = [];
        public void Show(string title, string body, string route) => Shown.Add((title, route));
    }

    private readonly Dictionary<Guid, Alerts> _alerts = [];
    private readonly Wire _wire = new();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"chess-test-{Guid.NewGuid()}");
    private LanService _a, _b;

    public LanServiceTests()
    {
        _a = Node(1001, "a");
        _b = Node(1002, "b");
        Meet(_a, _b);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>Starting a second node with the same data folder is what restarting the app amounts to.</summary>
    /// <param name="identity">Another player, holding the games of the folder named by <paramref name="data"/>.</param>
    private LanService Node(int port, string data, string? identity = null)
    {
        var signal = new StateSignal();
        var alerts = new Alerts();
        // The id lives beside the games, so wiping a computer's games does not make it a different player.
        var node = new LanService(_wire, signal, new PeerIdentity(Path.Combine(_folder, identity ?? data + "-identity")),
            new GameStore(signal, new KvFileStore(Path.Combine(_folder, data))), new PeerRegistry(), alerts, NullLogger<LanService>.Instance);
        _alerts[node.Id] = alerts;
        _wire.Ports[node.Id] = port;
        return _wire.Nodes[port] = node;
    }

    /// <summary>Smoke's discovery is what puts a peer on the list; the game then learns what that peer says about itself.</summary>
    private void Meet(LanService me, LanService them)
    {
        me.Peers.Seen(them.Id.ToString("N"), "peer", "127.0.0.1", _wire.Ports[them.Id]);
        me.Seen(them.Announce());
    }

    /// <summary>The one stored document that holds a node's games.</summary>
    private string Store(string data) => Assert.Single(Directory.GetFiles(Path.Combine(_folder, data), "*.json"));

    private async Task StartGame()
    {
        Assert.Null(await _a.ChallengeAsync(_b.Id, "chess", "white"));
        Assert.Null(await _b.AnswerChallengeAsync(_b.Snapshot().Incoming.Single().GameId, true));
    }

    [Fact]
    public async Task Challenger_contacting_the_opponent_before_their_board_is_ready_does_not_end_the_game()
    {
        _wire.AfterReply = _a.Tick;
        await StartGame();
        Assert.Null(_a.Snapshot().Game!.Result);
        Assert.Null(_b.Snapshot().Game!.Result);
    }

    [Fact]
    public async Task A_passing_server_error_does_not_end_the_game()
    {
        await StartGame();
        _wire.SyncFailure = HttpStatusCode.InternalServerError;
        Assert.Null(_a.Move("e2e4"));
        Assert.Null(_a.Snapshot().Game!.Result);
        _wire.SyncFailure = null;
        _a.Tick();
        Assert.Single(_b.Snapshot().Game!.Moves);
    }

    [Fact]
    public async Task An_opponent_who_lost_the_game_ends_it()
    {
        await StartGame();
        Assert.Null(_a.Move("e2e4"));
        _wire.SyncFailure = HttpStatusCode.NotFound;
        _a.OfferDraw();
        Assert.Equal("abandoned", _a.Snapshot().Game!.Result?.Reason);
    }

    [Fact]
    public async Task A_player_found_by_computer_name_is_reached_under_that_name()
    {
        var c = Node(1003, "c");
        Assert.Null(await _a.AddPeerAsync("localhost:1003"));
        Assert.Equal("localhost:1003", _a.Snapshot().Peers.Single(p => p.Id == c.Id).Address);
    }

    [Fact]
    public void Link_local_ipv6_addresses_are_accepted()
    {
        var c = Node(1003, "c");
        _a.Peers.Seen(c.Id.ToString("N"), "peer", "fe80::1%12", _wire.Ports[c.Id]);
        _a.Seen(c.Announce());
        Assert.Contains("fe80::1", _a.Snapshot().Peers.Single(p => p.Id == c.Id).Address);
    }

    [Fact]
    public async Task A_game_continues_after_both_players_restart_even_at_a_new_address()
    {
        await StartGame();
        Assert.Null(_a.Move("e2e4"));
        Assert.Null(_b.Move("e7e5"));

        _wire.Nodes.Clear();
        _b = Node(2002, "b");
        // Played while the opponent still looks for us at the old address.
        Assert.Null(_b.OfferDraw());
        _a = Node(1001, "a");
        Assert.True(_a.Snapshot().Game!.ConnectionLost);
        Assert.Null(_a.Move("g1f3"));
        Assert.Equal(2, _b.Snapshot().Game!.Moves.Length);

        Meet(_a, _b);
        Meet(_b, _a);
        await UntilAsync(() => _b.Snapshot().Game!.Moves.Length == 3);
        Assert.False(_a.Snapshot().Game!.ConnectionLost);
        Assert.True(_a.Snapshot().Game!.DrawOfferedToMe);
        Assert.Null(_b.Move("b8c6"));
        Assert.Equal(["e2e4", "e7e5", "g1f3", "b8c6"], _a.Snapshot().Game!.Moves);
    }

    [Fact]
    public async Task A_stranger_at_the_opponents_old_address_does_not_end_the_game()
    {
        await StartGame();
        _wire.Nodes.Clear();
        _a = Node(1001, "a");
        Node(1002, "stranger");
        _a.Tick();
        Assert.Null(_a.Snapshot().Game!.Result);

        // The real opponent, in contrast, is believed when they say the game is gone.
        Directory.Delete(Path.Combine(_folder, "b"), recursive: true);
        _b = Node(2002, "b");
        Meet(_a, _b);
        await UntilAsync(() => _a.Snapshot().Game!.Result?.Reason == "abandoned");
    }

    [Fact]
    public async Task An_offline_opponent_does_not_block_a_game_with_someone_else()
    {
        await StartGame();
        var first = _a.Snapshot().Game!.Id;
        _wire.Nodes.Clear();
        _a = Node(1001, "a");
        var c = Node(1003, "c");
        Meet(_a, c);
        Assert.False(_a.Snapshot().Busy);
        Assert.Null(await _a.ChallengeAsync(c.Id, "chess", "white"));
        Assert.Null(await c.AnswerChallengeAsync(c.Snapshot().Incoming.Single().GameId, true));

        Assert.True(_a.Snapshot().Busy);
        Assert.Equal(2, _a.Snapshot().Games.Length);
        Assert.Null(_a.OpenGame(Guid.Parse(first)));
        Assert.Equal(first, _a.Snapshot().Game!.Id);
        Assert.Equal(2, Node(1001, "a").Snapshot().Games.Length);
    }

    [Fact]
    public async Task Leaving_a_game_with_an_offline_opponent_removes_it_for_good()
    {
        await StartGame();
        _wire.Nodes.Clear();
        _a = Node(1001, "a");
        _a.LeaveGame();
        Assert.Empty(Node(1001, "a").Snapshot().Games);
    }

    [Fact]
    public async Task A_data_folder_from_another_computer_is_not_taken_over()
    {
        await StartGame();
        var file = Store("a");
        File.WriteAllText(file, File.ReadAllText(file).Replace(Environment.MachineName, "OTHER-PC"));
        var copy = Node(1009, "a", identity: "a-copy");
        Assert.NotEqual(_a.Id, copy.Id);
        Assert.Empty(copy.Snapshot().Games);
    }

    [Fact]
    public async Task A_damaged_file_is_set_aside()
    {
        await StartGame();
        var file = Store("a");
        File.WriteAllText(file, "{ broken");
        Assert.Empty(Node(1001, "a").Snapshot().Games);
        Assert.NotEmpty(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.corrupt-*"));
    }

    private List<(string Title, string Route)> Shown(LanService node) => _alerts[node.Id].Shown;

    /// <summary>The player has a game page in front of them, with this game on its board.</summary>
    private static void Look(LanService node, string? game = null, bool active = true)
    {
        node.PageOpened("page");
        node.PageLookedAt("page", active, game is null ? null : Guid.Parse(game));
    }

    [Fact]
    public async Task A_player_without_a_game_page_is_available_and_gets_a_notification()
    {
        Assert.Equal("available", _b.Announce().Status);
        Assert.Null(await _a.ChallengeAsync(_b.Id, "battleship", "white"));
        var (title, route) = Assert.Single(Shown(_b));
        Assert.EndsWith("challenges you", title);
        Assert.Equal("/battleship", route);
        Assert.Single(_b.Snapshot().Incoming);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task A_challenge_gives_no_notification_to_who_looks_at_a_game_page(bool active, int expected)
    {
        Look(_b, active: active);
        Assert.Null(await _a.ChallengeAsync(_b.Id, "chess", "white"));
        Assert.Equal(expected, Shown(_b).Count);
    }

    [Fact]
    public async Task Challenges_sent_over_and_over_give_one_notification()
    {
        for (var i = 0; i < 3; i++)
        {
            Assert.Null(await _a.ChallengeAsync(_b.Id, "chess", "white"));
            await _a.CancelChallengeAsync();
        }
        Assert.Single(Shown(_b));
    }

    [Fact]
    public async Task The_challenger_hears_that_the_game_started()
    {
        await StartGame();
        var (title, route) = Assert.Single(Shown(_a));
        Assert.EndsWith("accepted your challenge", title);
        Assert.Equal($"/chess?game={_a.Snapshot().Game!.Id}", route);
    }

    [Fact]
    public async Task Each_turn_gives_one_notification_unless_the_player_looks_at_that_game()
    {
        await StartGame();
        var game = _b.Snapshot().Game!.Id;
        Shown(_a).Clear();
        Shown(_b).Clear();

        Assert.Null(_a.Move("e2e4"));
        _a.Tick();
        _b.Tick();
        Assert.Equal([("Your turn in Chess", $"/chess?game={game}")], Shown(_b));
        Assert.Empty(Shown(_a));

        Look(_a, game);
        Assert.Null(_b.Move("e7e5"));
        Assert.Empty(Shown(_a));

        // Another game page does not show this board.
        Look(_b);
        Assert.Null(_a.Move("g1f3"));
        Assert.Equal(2, Shown(_b).Count);

        _a.PageClosed("page");
        _a.PageLookedAt("page", true, Guid.Parse(game));
        Assert.Null(_b.Move("b8c6"));
        Assert.Single(Shown(_a));
    }

    [Fact]
    public async Task The_end_of_a_game_is_not_a_turn()
    {
        await StartGame();
        Shown(_b).Clear();
        Assert.Null(_a.Resign());
        Assert.NotNull(_b.Snapshot().Game!.Result);
        Assert.Empty(Shown(_b));
    }

    private async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            foreach (var node in _wire.Nodes.Values.ToList()) node.Tick();
            await Task.Delay(100);
        }
        Assert.True(condition());
    }
}
