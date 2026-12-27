using System.Text.Json;
using Smoke.Peers;
using Xunit;

namespace Smoke.Tests;

/// <summary>Lobby and race rules of <see cref="GameFeature"/>. No peer is live here, so sends to other peers are skipped.</summary>
public sealed class GameFeatureTests
{
    private static GameFeature NewGame(string name)
    {
        var identity = new PeerIdentity(Path.Combine(Path.GetTempPath(), "smoke-game-tests", Guid.NewGuid().ToString("N")));
        identity.Rename(name);
        return new GameFeature(identity, new PeerRegistry());
    }

    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value, PeerProtocol.JsonOptions);

    private static JsonElement State(GameFeature game) => Json(game.State());

    private static PeerEnvelope From(string id, string name, string kind, object payload) =>
        new(Guid.NewGuid().ToString("N"), kind, id, name, DateTime.UtcNow, Json(payload));

    private static string HostedLobbyId(GameFeature game) =>
        State(game).GetProperty("hosting").GetProperty("id").GetString()!;

    // Host opens a race, one peer joins, and the host starts it.
    private static async Task<GameFeature> StartedRaceAsync(string difficulty)
    {
        var host = NewGame("Alice");
        host.Create(difficulty);
        var lobbyId = HostedLobbyId(host);
        await host.HandleAsync(From("peer-bob", "Bob", GameFeature.JoinKind, new { lobbyId }));
        await host.StartNowAsync();
        return host;
    }

    [Fact]
    public async Task Create_opens_a_race_and_rejects_a_second_one()
    {
        var host = NewGame("Alice");
        host.Create("easy");

        var hosting = State(host).GetProperty("hosting");
        Assert.Equal("easy", hosting.GetProperty("difficulty").GetString());
        Assert.Throws<InvalidOperationException>(() => host.Create("hard"));
    }

    [Fact]
    public async Task Create_rejects_an_unknown_difficulty()
    {
        var host = NewGame("Alice");
        Assert.Throws<ArgumentException>(() => host.Create("insane"));
        Assert.Equal(JsonValueKind.Null, State(host).GetProperty("hosting").ValueKind);
    }

    [Fact]
    public async Task Cancel_withdraws_the_open_race_and_cannot_be_repeated()
    {
        var host = NewGame("Alice");
        host.Create("easy");
        var lobbyId = HostedLobbyId(host);
        await host.HandleAsync(From("peer-bob", "Bob", GameFeature.JoinKind, new { lobbyId }));

        await host.CancelAsync();

        Assert.Equal(JsonValueKind.Null, State(host).GetProperty("hosting").ValueKind);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartNowAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.CancelAsync());
        host.Create("hard");
        Assert.Equal("hard", State(host).GetProperty("hosting").GetProperty("difficulty").GetString());
    }

    [Fact]
    public async Task Start_with_no_joined_player_is_allowed_for_a_solo_race()
    {
        var host = NewGame("Alice");
        host.Create("easy");
        await host.StartNowAsync();
    }

    [Fact]
    public async Task Start_without_an_open_race_is_rejected()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => NewGame("Alice").StartNowAsync());
    }

    [Fact]
    public async Task Joined_peer_shows_in_the_lobby_and_start_begins_the_race()
    {
        var host = NewGame("Alice");
        host.Create("medium");
        var lobbyId = HostedLobbyId(host);
        await host.HandleAsync(From("peer-bob", "Bob", GameFeature.JoinKind, new { lobbyId }));
        Assert.Equal(1, State(host).GetProperty("hosting").GetProperty("players").GetArrayLength());

        await host.StartNowAsync();

        var state = State(host);
        Assert.Equal(JsonValueKind.Null, state.GetProperty("hosting").ValueKind);
        var race = state.GetProperty("race");
        Assert.Equal(lobbyId, race.GetProperty("lobbyId").GetString());
        Assert.Equal("medium", race.GetProperty("difficulty").GetString());
        // Bob is not a live peer here, so he is left out of the race rather than counted as playing.
        Assert.Equal(1, race.GetProperty("players").GetArrayLength());
    }

    [Fact]
    public async Task Join_for_a_race_not_hosted_here_is_rejected()
    {
        var host = NewGame("Alice");
        await Assert.ThrowsAsync<ArgumentException>(() =>
            host.HandleAsync(From("peer-bob", "Bob", GameFeature.JoinKind, new { lobbyId = "nope" })));
    }

    [Fact]
    public async Task Peer_announcement_is_listed_until_its_join_window_ends()
    {
        var joiner = NewGame("Bob");
        await joiner.HandleAsync(From("peer-alice", "Alice", GameFeature.OpenKind,
            new { lobbyId = "L1", difficulty = "hard", joinUntilUtc = DateTime.UtcNow.AddSeconds(30) }));
        await joiner.HandleAsync(From("peer-alice", "Alice", GameFeature.OpenKind,
            new { lobbyId = "L2", difficulty = "hard", joinUntilUtc = DateTime.UtcNow.AddSeconds(-5) }));

        var open = State(joiner).GetProperty("open");
        Assert.Equal(1, open.GetArrayLength());
        Assert.Equal("L1", open[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Start_from_a_host_you_did_not_join_is_rejected()
    {
        var joiner = NewGame("Bob");
        await Assert.ThrowsAsync<ArgumentException>(() => joiner.HandleAsync(From("peer-alice", "Alice", GameFeature.StartKind,
            new { lobbyId = "L1", seed = 5, difficulty = "easy", players = Array.Empty<object>() })));
    }

    [Fact]
    public async Task Progress_is_recorded_and_only_race_players_may_send_it()
    {
        var host = await StartedRaceAsync("easy");
        var lobbyId = State(host).GetProperty("race").GetProperty("lobbyId").GetString()!;

        await host.ReportProgressAsync(new GameFeature.PlayerProgress(10, 71, 1, false, 4000, 14000));
        var me = State(host).GetProperty("race").GetProperty("players")[0];
        Assert.Equal(10, me.GetProperty("progress").GetProperty("revealed").GetInt32());

        await Assert.ThrowsAsync<ArgumentException>(() => host.HandleAsync(From("stranger", "Eve", GameFeature.ProgressKind,
            new { lobbyId, revealed = 1, safe = 71, hits = 0, finished = false, elapsedMs = 1000, score = 1000 })));
    }

    [Fact]
    public async Task A_finished_report_ends_the_race_for_everyone()
    {
        var host = await StartedRaceAsync("easy");
        Assert.False(State(host).GetProperty("race").GetProperty("ended").GetBoolean());

        await host.ReportProgressAsync(new GameFeature.PlayerProgress(71, 71, 1, true, 9000, 19000));

        Assert.True(State(host).GetProperty("race").GetProperty("ended").GetBoolean());
    }

    [Fact]
    public async Task A_mine_hit_without_finishing_does_not_end_the_race()
    {
        var host = await StartedRaceAsync("easy");
        await host.ReportProgressAsync(new GameFeature.PlayerProgress(5, 71, 2, false, 3000, 23000));
        Assert.False(State(host).GetProperty("race").GetProperty("ended").GetBoolean());
    }

    [Fact]
    public async Task A_player_the_page_reports_as_out_ends_a_race_nobody_else_is_in()
    {
        var host = await StartedRaceAsync("easy");
        // Through the controller, because the page's report once lost its "failed" there.
        var report = JsonSerializer.Deserialize<Smoke.Web.Controllers.RaceProgressRequest>(
            """{"revealed":5,"safe":71,"hits":4,"finished":false,"failed":true,"elapsedMs":3000,"score":43000}""", JsonSerializerOptions.Web)!;
        await new Smoke.Web.Controllers.GameController(host).Progress(report);

        var race = State(host).GetProperty("race");
        Assert.True(race.GetProperty("players")[0].GetProperty("progress").GetProperty("failed").GetBoolean());
        Assert.True(race.GetProperty("ended").GetBoolean());
    }

    [Fact]
    public async Task Reporting_progress_outside_a_race_is_rejected()
    {
        var host = NewGame("Alice");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.ReportProgressAsync(new GameFeature.PlayerProgress(0, 0, 0, false, 0, 0)));
    }

    [Fact]
    public async Task Notify_needs_an_open_race_and_an_online_peer()
    {
        var host = NewGame("Alice");
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.NotifyAsync("peer-bob"));
        host.Create("easy");
        await Assert.ThrowsAsync<KeyNotFoundException>(() => host.NotifyAsync("peer-bob"));
    }

    [Fact]
    public async Task Leaving_a_race_clears_it_so_a_new_one_can_open()
    {
        var host = await StartedRaceAsync("easy");
        Assert.Throws<InvalidOperationException>(() => host.Create("hard"));

        host.DismissRace();
        Assert.Equal(JsonValueKind.Null, State(host).GetProperty("race").ValueKind);
        host.Create("hard");
        Assert.Equal("hard", State(host).GetProperty("hosting").GetProperty("difficulty").GetString());
    }
}
