using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Smoke.Games.Chess;
using Smoke.Games.ConnectFour;
using Smoke.Games.Lan;
using Smoke.Games.Solo;
using Smoke.Games.Web;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

public class ConnectFourTests
{
    private readonly FourPeerGame _first, _second;

    public ConnectFourTests()
    {
        var id = Guid.NewGuid();
        _first = new FourPeerGame(id, "token", true, Guid.NewGuid(), "Second", new Uri("http://second"));
        _second = new FourPeerGame(id, "token", false, Guid.NewGuid(), "First", new Uri("http://first"));
    }

    private static int[] Game(string columns) => [.. columns.Select(c => c - '0')];

    private void Exchange()
    {
        var (fromFirst, fromSecond) = (_first.ToSync(), _second.ToSync());
        Assert.True(_second.Merge(fromFirst, out _));
        Assert.True(_first.Merge(fromSecond, out _));
        Assert.Equal(_first.Result, _second.Result);
        Assert.Equal(_first.Drops, _second.Drops);
    }

    [Theory]
    [InlineData("0011223", new[] { 0, 1, 2, 3 })]
    [InlineData("0101010", new[] { 0, 7, 14, 21 })]
    [InlineData("01122323363", new[] { 0, 8, 16, 24 })]
    [InlineData("65544343303", new[] { 6, 12, 18, 24 })]
    [InlineData("001122", null)]
    public void Rows_of_four_are_found_in_every_direction(string drops, int[]? line) => Assert.Equal(line, Four.Line(Game(drops)));

    [Fact]
    public void Rows_do_not_continue_around_the_edge() => Assert.Null(Four.Line(Game("4455660010")));

    [Fact]
    public void Full_columns_and_finished_games_take_no_more_discs()
    {
        Assert.False(Four.CanDrop(Game("000000"), 0));
        Assert.True(Four.CanDrop(Game("00000"), 0));
        Assert.False(Four.CanDrop([], 7));
        Assert.False(Four.CanDrop(Game("0011223"), 5));
        Assert.False(Four.IsLegal(Game("00112235")));
        Assert.True(Four.IsLegal(Game("0011223")));
    }

    [Theory]
    [InlineData("001122", 3)]  // wins
    [InlineData("0101015", 1)] // wins upwards
    [InlineData("00112", -1)]
    public void Computer_takes_a_win_and_blocks_one(string drops, int expected)
    {
        foreach (var level in Enum.GetValues<Level>())
        {
            var column = Dropper.ChooseColumn(level, Game(drops), new Random(1), TimeSpan.FromMilliseconds(100));
            if (expected >= 0) Assert.Equal(expected, column);
            // Three in a row with one open end must be blocked by all but Easy.
            else if (level != Level.Easy) Assert.Equal(3, column);
        }
    }

    [Theory]
    [InlineData(Level.Medium, Level.Easy, 20, 15)]
    [InlineData(Level.Hard, Level.Medium, 10, 7)]
    public void Stronger_levels_win_more(Level strong, Level weak, int games, int atLeast)
    {
        double points = 0;
        for (var seed = 0; seed < games; seed++)
        {
            var random = new Random(seed);
            var drops = new List<int>();
            while (Four.Line(drops) is null && drops.Count < Four.Cells)
            {
                var level = drops.Count % 2 == seed % 2 ? strong : weak;
                var column = Dropper.ChooseColumn(level, drops, random, TimeSpan.FromMilliseconds(60));
                Assert.True(Four.CanDrop(drops, column));
                drops.Add(column);
            }
            points += Four.Line(drops) is null ? 0.5 : (drops.Count - 1) % 2 == seed % 2 ? 1 : 0;
        }
        Assert.True(points >= atLeast, $"{strong} scored {points} of {games} against {weak}");
    }

    [Fact]
    public void Network_players_take_turns_until_one_wins()
    {
        Assert.False(_second.Drop(0));
        foreach (var column in Game("0011223"))
        {
            var mover = _first.MyTurn ? _first : _second;
            Assert.True(mover.Drop(column));
            Assert.False(mover.Drop(column));
            Exchange();
            Exchange();
        }
        Assert.Equal(new GameResult("white", "line"), _second.Result);
    }

    [Fact]
    public void A_full_board_is_a_draw()
    {
        foreach (var column in Game("010101101010232323323232454545545454666666"))
        {
            Assert.True((_first.MyTurn ? _first : _second).Drop(column));
            Exchange();
        }
        Assert.Equal(new GameResult(null, "full"), _first.Result);
    }

    [Fact]
    public void Impossible_records_are_refused()
    {
        var sync = _first.ToSync();
        Assert.False(_second.Merge(sync with { Four = new FourRecord([7], false) }, out _));
        Assert.False(_second.Merge(sync with { Four = new FourRecord([1, 2], false) }, out _));
        Assert.False(_first.Merge(sync with { Four = new FourRecord([1], false) }, out _));
        Assert.False(_second.Merge(sync with { Four = null }, out _));
    }

    [Fact]
    public void Crossing_resignations_and_moves_converge()
    {
        _first.Drop(3);
        _second.Resign();
        Exchange();
        Assert.Equal("white", _first.Result?.Winner);
        var both = new ConnectFourTests();
        both._first.Resign();
        both._second.Resign();
        both.Exchange();
        Assert.Equal("black", both._first.Result?.Winner);
    }

    [Fact]
    public void A_restored_game_goes_on()
    {
        _first.Drop(3);
        Exchange();
        var saved = JsonSerializer.Deserialize<SavedPeerGame>(JsonSerializer.Serialize(_second.ToSaved()))!;
        var restored = Assert.IsType<FourPeerGame>(PeerGame.Restore(saved));
        Assert.True(restored.Drop(3));
        Assert.True(_first.Merge(restored.ToSync(), out _));
        Assert.True(_first.MyTurn);
    }

    [Fact]
    public async Task Game_against_the_computer_survives_a_restart_and_moves_can_be_taken_back()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"chess-test-{Guid.NewGuid()}");
        SoloFourService Start()
        {
            var signal = new StateSignal();
            return new SoloFourService(signal, new GameStore(signal, new KvFileStore(folder)), NullLogger<SoloFourService>.Instance);
        }
        async Task<FourView> Reached(SoloFourService s, int drops)
        {
            for (var i = 0; i < 60 && s.Snapshot()!.Drops.Length < drops; i++) await Task.Delay(100);
            Assert.Equal(drops, s.Snapshot()!.Drops.Length);
            return s.Snapshot()!;
        }
        try
        {
            var solo = Start();
            solo.Start("black", Level.Easy);
            Assert.False((await Reached(solo, 1)).CanUndo);
            Assert.Null(solo.Drop(3));
            await Reached(solo, 3);
            solo.Undo();
            await Reached(solo, 1);
            // Taken back while the computer thinks: its late answer must not appear.
            Assert.Null(solo.Drop(4));
            solo.Undo();
            await Task.Delay(900);
            var restarted = await Reached(Start(), 1);
            Assert.True(restarted.MyTurn);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
