using Microsoft.Extensions.Logging.Abstractions;
using Smoke.Games.Chess;
using Smoke.Games.Solo;
using Smoke.Games.Web;
using Smoke.Storage;
using Xunit;

namespace Smoke.Tests;

public sealed class SoloServiceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"chess-test-{Guid.NewGuid()}");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private SoloService Start()
    {
        var signal = new StateSignal();
        return new SoloService(signal, new GameStore(signal, new KvFileStore(_folder)), NullLogger<SoloService>.Instance);
    }

    [Fact]
    public async Task Game_continues_after_a_restart_while_the_computer_was_thinking()
    {
        var solo = Start();
        solo.Start("white", Level.Easy);
        Assert.Null(solo.Move("e2e4"));
        solo.Resign();
        solo.Undo();
        Assert.Null(solo.Move("d2d4"));

        var restarted = Start();
        for (var i = 0; i < 50 && restarted.Snapshot()!.Moves.Length < 2; i++) await Task.Delay(100);
        var game = restarted.Snapshot()!;
        Assert.Equal("d2d4", game.Moves[0]);
        Assert.Equal(2, game.Moves.Length);
        Assert.Equal(("white", "Easy", null), (game.MyColor, game.Level, game.Result));
        // Lets the first instance finish its own reply before the folder is removed.
        for (var i = 0; i < 50 && solo.Snapshot()!.Thinking; i++) await Task.Delay(100);
    }
}
