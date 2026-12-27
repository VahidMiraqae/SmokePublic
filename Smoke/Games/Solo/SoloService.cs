using Microsoft.Extensions.Logging;
using Smoke.Games.Chess;
using Smoke.Games.Web;

namespace Smoke.Games.Solo;

/// <summary>The game against the computer. One at a time, saved after every move.</summary>
public sealed class SoloService
{
    private const string StoreName = "chess";

    private sealed record SavedGame(Guid Id, bool PlaysWhite, bool Resigned, Level Level, string[] Moves);

    private readonly StateSignal signal;
    private readonly GameStore store;
    private readonly ILogger<SoloService> logger;

    public SoloService(StateSignal signal, GameStore store, ILogger<SoloService> logger)
    {
        (this.signal, this.store, this.logger) = (signal, store, logger);
        if (store.Load<SavedGame>(StoreName) is not { } saved) return;
        try { _game = ChessGame.Replay(saved.Moves); }
        catch (Exception e) when (e is InvalidOperationException or ArgumentNullException)
        {
            logger.LogError(e, "Skipped the unreadable game against the computer.");
            return;
        }
        (_id, _playsWhite, _resigned, _level) = (saved.Id, saved.PlaysWhite, saved.Resigned, Enum.IsDefined(saved.Level) ? saved.Level : Level.Medium);
        lock (_lock) ThinkIfNeeded();
    }

    private void Save() => store.Save(StoreName, new SavedGame(_id, _playsWhite, _resigned, _level, [.. _game!.Moves.Select(m => m.ToString())]));

    private readonly Lock _lock = new();
    private ChessGame? _game;
    private Guid _id;
    private bool _playsWhite, _resigned;
    private Level _level;
    private CancellationTokenSource? _thinking;

    private GameResult? Result => _game?.Outcome ?? (_resigned ? new GameResult(_playsWhite ? "black" : "white", "resignation") : null);
    // As black, the computer's opening move alone leaves nothing of ours to take back.
    private bool CanUndo => _game is not null && _game.Moves.Count > (_playsWhite ? 0 : 1);

    public GameView? Snapshot()
    {
        lock (_lock)
            return _game is null ? null : GameView.From(_id.ToString(), _game, _playsWhite, $"Computer ({_level})", Result) with
            {
                Thinking = _thinking is not null,
                CanUndo = CanUndo,
                Level = _level.ToString(),
            };
    }

    public void Start(string color, Level level)
    {
        lock (_lock)
        {
            StopThinking();
            (_game, _id, _resigned, _level) = (new ChessGame(), Guid.NewGuid(), false, Enum.IsDefined(level) ? level : Level.Medium);
            _playsWhite = color == "white" || (color != "black" && Random.Shared.Next(2) == 0);
            Save();
            ThinkIfNeeded();
        }
        signal.Notify();
    }

    public string? Move(string uci)
    {
        lock (_lock)
        {
            if (_game is null || Result is not null || _game.WhiteToMove != _playsWhite || !_game.TryMove(uci)) return "That move isn't possible.";
            Save();
            ThinkIfNeeded();
        }
        signal.Notify();
        return null;
    }

    /// <summary>Takes back the player's last move, and the computer's reply if there was one.</summary>
    public void Undo()
    {
        lock (_lock)
        {
            if (!CanUndo) return;
            StopThinking();
            var keep = _game!.Moves.Count - (_game.WhiteToMove == _playsWhite ? 2 : 1);
            _game = ChessGame.Replay(_game.Moves.Take(keep).Select(m => m.ToString()));
            _resigned = false;
            Save();
        }
        signal.Notify();
    }

    public void Resign()
    {
        lock (_lock)
        {
            if (_game is null || Result is not null) return;
            StopThinking();
            _resigned = true;
            Save();
        }
        signal.Notify();
    }

    private void StopThinking()
    {
        _thinking?.Cancel();
        _thinking = null;
    }

    private void ThinkIfNeeded()
    {
        if (_game is null || Result is not null || _game.WhiteToMove == _playsWhite) return;
        var thinking = _thinking = new CancellationTokenSource();
        // The engine gets its own copy, so the live game can change while it thinks.
        var copy = ChessGame.Replay(_game.Moves.Select(m => m.ToString()));
        var level = _level;
        _ = Task.Run(async () =>
        {
            try
            {
                var pause = Task.Delay(500, thinking.Token);
                var move = Engine.ChooseMove(copy, level, thinking.Token);
                await pause;
                lock (_lock)
                {
                    if (_thinking != thinking) return;
                    _thinking = null;
                    _game!.TryMove(move.ToString());
                    Save();
                }
                signal.Notify();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { logger.LogError(e, "The computer opponent failed to move."); }
        });
    }
}
