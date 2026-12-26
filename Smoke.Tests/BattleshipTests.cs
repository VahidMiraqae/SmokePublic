using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Smoke.Games.Battleship;
using Smoke.Games.Chess;
using Smoke.Games.Lan;
using Smoke.Games.Solo;
using Smoke.Games.Web;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

public class BattleshipTests
{
    /// <summary>Ships lie in rows A to E of the grid's first five rows, each starting at the left edge.</summary>
    private static readonly Ship[] Rows = [new(0, 5, false), new(10, 4, false), new(20, 3, false), new(30, 3, false), new(40, 2, false)];

    private readonly BattlePeerGame _first, _second;

    public BattleshipTests()
    {
        var id = Guid.NewGuid();
        _first = new BattlePeerGame(id, "token", true, Guid.NewGuid(), "Second", new Uri("http://second"));
        _second = new BattlePeerGame(id, "token", false, Guid.NewGuid(), "First", new Uri("http://first"));
    }

    private void Exchange()
    {
        // As over the network: a message, and the reply to it.
        Assert.True(_second.Merge(_first.ToSync(), out _));
        Assert.True(_first.Merge(_second.ToSync(), out _));
        Assert.True(_second.Merge(_first.ToSync(), out _));
        Assert.Equal(_first.Result, _second.Result);
    }

    private void Begin()
    {
        Assert.True(_first.Place(Rows));
        Assert.True(_second.Place(Rows));
        Exchange();
    }

    [Fact]
    public void Only_proper_fleets_are_accepted()
    {
        Assert.True(Fleet.IsValid(Rows));
        Assert.False(Fleet.IsValid(null));
        Assert.False(Fleet.IsValid(Rows[..4]));
        Assert.False(Fleet.IsValid([.. Rows[..4], new Ship(30, 2, false)]));
        Assert.False(Fleet.IsValid([.. Rows[..4], new Ship(49, 2, false)]));
        Assert.False(Fleet.IsValid([.. Rows[..4], new Ship(95, 2, true)]));
        for (var seed = 0; seed < 200; seed++) Assert.True(Fleet.IsValid(Fleet.Random(new Random(seed))));
    }

    [Fact]
    public void Players_take_turns_and_learn_hits_misses_and_sinkings()
    {
        Assert.False(_first.Shoot(0));
        Begin();
        Assert.False(_second.Shoot(0));
        Assert.True(_first.Shoot(40));
        Assert.False(_first.Shoot(41));
        Exchange();
        Assert.True(_first.AnswersToMe[0].Hit);
        Assert.True(_second.Shoot(99));
        Exchange();
        Assert.False(_second.AnswersToMe[0].Hit);
        Assert.False(_first.Shoot(40));
        Assert.True(_first.Shoot(41));
        Exchange();
        Assert.Equal([40, 41], _first.AnswersToMe[1].Sunk!);
    }

    [Fact]
    public void A_full_game_ends_with_both_fleets_checked()
    {
        Begin();
        var targets = Rows.SelectMany(s => s.Cells()).ToArray();
        for (var i = 0; i < targets.Length; i++)
        {
            Assert.Null(_first.ToSync().Battle!.Reveal);
            Assert.True(_first.Shoot(targets[i]));
            Exchange();
            if (i < targets.Length - 1) { Assert.True(_second.Shoot(99 - i)); Exchange(); }
        }
        Assert.Equal(new GameResult("white", "sunk"), _second.Result);
        Assert.True(_first.Verified);
        Assert.True(_second.Verified);
    }

    [Fact]
    public void The_ships_never_leave_the_computer_during_the_game()
    {
        Begin();
        var message = JsonSerializer.Serialize(_second.ToSync());
        Assert.DoesNotContain("Vertical", message);
        Assert.Null(BattleView.ForLan(_first, false).EnemyFleet);
    }

    [Fact]
    public void Denying_a_hit_loses_the_game()
    {
        Begin();
        Assert.True(_first.Shoot(0));
        Assert.True(_second.Merge(_first.ToSync(), out _));
        GameSync Lie(GameSync s) => s with { Battle = s.Battle! with { Answers = [.. s.Battle.Answers.Select(_ => new Answer(false))] } };
        Assert.True(_first.Merge(Lie(_second.ToSync()), out _));
        Assert.False(_first.AnswersToMe[0].Hit);
        _second.Resign();
        Assert.True(_first.Merge(Lie(_second.ToSync()), out _));
        Assert.Equal(new GameResult("white", "cheating"), _first.Result);
    }

    [Fact]
    public void Moving_the_ships_is_noticed()
    {
        Begin();
        _second.Resign();
        var sync = _second.ToSync();
        var moved = sync.Battle!.Reveal! with { Fleet = [new Ship(50, 5, false), .. Rows[1..]] };
        Assert.True(_first.Merge(sync with { Battle = sync.Battle with { Reveal = moved } }, out _));
        Assert.Equal("cheating", _first.Result?.Reason);
        Assert.Null(_first.RevealedFleet);
    }

    [Fact]
    public void Impossible_records_are_refused()
    {
        Begin();
        Assert.True(_first.Shoot(0));
        Exchange();
        var good = _second.ToSync().Battle!;
        bool Accepts(BattleRecord r) => _first.Merge(_second.ToSync() with { Battle = r }, out _);
        Assert.False(Accepts(good with { Commitment = "other" }));
        Assert.False(Accepts(good with { Shots = [1, 2] }));
        Assert.False(Accepts(good with { Shots = [100] }));
        Assert.False(Accepts(good with { Answers = [new Answer(false)] }));
        Assert.False(Accepts(good with { Answers = [.. good.Answers, new Answer(false)] }));
        Assert.True(Accepts(good with { Shots = [1] }));
    }

    [Fact]
    public void Resigning_while_a_shot_is_on_its_way_and_together_both_converge()
    {
        Begin();
        _first.Shoot(0);
        _second.Resign();
        Exchange();
        Assert.Equal("white", _first.Result?.Winner);

        var (a, b) = (new BattleshipTests(), 0);
        a._first.Resign();
        a._second.Resign();
        a.Exchange();
        Assert.Equal("black", a._second.Result?.Winner);
    }

    [Fact]
    public void A_restored_game_goes_on()
    {
        Begin();
        _first.Shoot(0);
        Exchange();
        var saved = JsonSerializer.Deserialize<SavedPeerGame>(JsonSerializer.Serialize(_second.ToSaved()))!;
        var restored = Assert.IsType<BattlePeerGame>(PeerGame.Restore(saved));
        Assert.True(restored.Shoot(0));
        Assert.True(_first.Merge(restored.ToSync(), out _));
        Assert.True(_first.MyTurn);
    }

    [Fact]
    public void Chess_games_saved_by_earlier_versions_still_load()
    {
        const string old = """{"id":"7d444840-9dc0-11d1-b245-5ffdce74fad2","token":"t","playsWhite":true,"opponentId":"7d444840-9dc0-11d1-b245-5ffdce74fad3","opponentName":"Bob","opponentAddress":"http://192.168.1.2:5080/","moves":["e2e4"],"mine":{"offers":0,"answered":0,"drawAccepted":false,"resigned":false},"theirs":{"offers":1,"answered":0,"drawAccepted":false,"resigned":false}}""";
        var game = Assert.IsType<ChessPeerGame>(PeerGame.Restore(JsonSerializer.Deserialize<SavedPeerGame>(old, JsonSerializerOptions.Web)!));
        Assert.Single(game.Chess.Moves);
        Assert.True(game.DrawOfferedToMe);
    }

    [Fact]
    public void Stronger_gunners_need_fewer_shots()
    {
        double Average(Level level) => Enumerable.Range(0, 40).Average(seed =>
        {
            var random = new Random(seed);
            var fleet = Fleet.Random(random);
            var shots = new List<int>();
            while (!Fleet.IsDestroyed(Fleet.Judge(fleet, shots)))
            {
                var shot = Gunner.ChooseShot(level, shots, Fleet.Judge(fleet, shots), random);
                Assert.DoesNotContain(shot, shots);
                shots.Add(shot);
            }
            return shots.Count;
        });
        var (easy, medium, hard) = (Average(Level.Easy), Average(Level.Medium), Average(Level.Hard));
        Assert.True(easy > medium + 3 && medium > hard + 3 && hard < 50, $"easy {easy}, medium {medium}, hard {hard}");
    }

    [Fact]
    public async Task Game_against_the_computer_survives_a_restart()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"chess-test-{Guid.NewGuid()}");
        SoloBattleService Start()
        {
            var signal = new StateSignal();
            return new SoloBattleService(signal, new GameStore(signal, new KvFileStore(folder)), NullLogger<SoloBattleService>.Instance);
        }
        try
        {
            var solo = Start();
            solo.Start(Level.Hard);
            Assert.NotNull(solo.Shoot(0));
            Assert.Null(solo.Place(Rows));
            Assert.Null(solo.Shoot(55));
            Assert.NotNull(solo.Shoot(56));
            for (var i = 0; i < 50 && solo.Snapshot()!.EnemyShots.Length == 0; i++) await Task.Delay(100);
            var restarted = Start().Snapshot()!;
            Assert.Equal((1, 1, true, null), (restarted.MyShots.Length, restarted.EnemyShots.Length, restarted.MyTurn, restarted.EnemyFleet));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
