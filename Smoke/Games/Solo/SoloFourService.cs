using Microsoft.Extensions.Logging;
using Smoke.Games.Chess;
using Smoke.Games.ConnectFour;
using Smoke.Games.Web;

namespace Smoke.Games.Solo;

/// <summary>Connect Four against the computer. One game at a time, saved after every drop.</summary>
public sealed class SoloFourService
{
    private const string StoreName = "connect-four";

    /// <summary>Never changed in place, so a move worked out for an older state is easy to recognise.</summary>
    private sealed record SavedGame(Guid Id, Level Level, bool PlaysFirst, int[] Drops, bool Resigned);

    private readonly StateSignal _signal;
    private readonly GameStore _store;
    private readonly ILogger<SoloFourService> _logger;
    private readonly Lock _lock = new();
    private SavedGame? _game;

    public SoloFourService(StateSignal signal, GameStore store, ILogger<SoloFourService> logger)
    {
        (_signal, _store, _logger) = (signal, store, logger);
        if (store.Load<SavedGame>(StoreName) is not { } saved || !Four.IsLegal(saved.Drops)) return;
        _game = saved;
        ThinkIfNeeded(saved);
    }

    private static bool PlayersTurn(SavedGame g) => g.Drops.Length % 2 == (g.PlaysFirst ? 0 : 1);

    private static (bool? Won, string? Reason) Result(SavedGame g) =>
        Four.Line(g.Drops) is not null ? (!PlayersTurn(g), "line")
        : g.Drops.Length == Four.Cells ? (null, "full")
        : g.Resigned ? (false, "resignation") : (null, null);

    // When the computer started, its opening alone leaves nothing of ours to take back.
    private static bool CanUndo(SavedGame g) => g.Drops.Length > (g.PlaysFirst ? 0 : 1);

    public FourView? Snapshot()
    {
        lock (_lock)
        {
            if (_game is not { } g) return null;
            var (won, reason) = Result(g);
            return FourView.From(g.Id, $"Computer ({g.Level})", g.PlaysFirst, g.Drops, reason is null && PlayersTurn(g), won, reason) with
            {
                Level = g.Level.ToString(),
                CanUndo = CanUndo(g),
            };
        }
    }

    /// <param name="first">"white" when the player starts, "black" when the computer does, anything else for chance.</param>
    public void Start(string first, Level level) => Change(_ => new SavedGame(
        Guid.NewGuid(), Enum.IsDefined(level) ? level : Level.Medium, first == "white" || (first != "black" && Random.Shared.Next(2) == 0), [], false));

    public string? Drop(int column) => Change(g =>
        g is not null && Result(g).Reason is null && PlayersTurn(g) && Four.CanDrop(g.Drops, column) ? g with { Drops = [.. g.Drops, column] } : null)
        ? null : "You can't drop a disc there now.";

    /// <summary>Takes back the player's last disc, and the computer's reply if there was one.</summary>
    public void Undo() => Change(g => g is not null && CanUndo(g) ? g with { Drops = g.Drops[..^(PlayersTurn(g) ? 2 : 1)], Resigned = false } : null);

    public void Resign() => Change(g => g is not null && Result(g).Reason is null ? g with { Resigned = true } : null);

    private bool Change(Func<SavedGame?, SavedGame?> change)
    {
        lock (_lock)
        {
            if (change(_game) is not { } next) return false;
            _game = next;
            _store.Save(StoreName, next);
        }
        ThinkIfNeeded(_game);
        _signal.Notify();
        return true;
    }

    private void ThinkIfNeeded(SavedGame game)
    {
        if (Result(game).Reason is not null || PlayersTurn(game)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var pause = Task.Delay(600);
                var column = Dropper.ChooseColumn(game.Level, game.Drops, Random.Shared);
                await pause;
                // Too late if the player has taken back, resigned or started again in the meantime.
                Change(now => ReferenceEquals(now, game) ? game with { Drops = [.. game.Drops, column] } : null);
            }
            catch (Exception e) { _logger.LogError(e, "The computer opponent failed to move."); }
        });
    }
}
