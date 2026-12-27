using Microsoft.Extensions.Logging;
using Smoke.Games.Battleship;
using Smoke.Games.Chess;
using Smoke.Games.Web;

namespace Smoke.Games.Solo;

/// <summary>Battleship against the computer. One game at a time, saved after every shot. The player shoots first.</summary>
public sealed class SoloBattleService
{
    private const string StoreName = "battleship";

    private sealed record SavedGame(Guid Id, Level Level, Ship[]? MyFleet, Ship[] EnemyFleet, List<int> MyShots, List<int> EnemyShots, bool Resigned);

    private readonly StateSignal _signal;
    private readonly GameStore _store;
    private readonly ILogger<SoloBattleService> _logger;
    private readonly Lock _lock = new();
    private SavedGame? _game;
    private bool _thinking;

    public SoloBattleService(StateSignal signal, GameStore store, ILogger<SoloBattleService> logger)
    {
        (_signal, _store, _logger) = (signal, store, logger);
        if (store.Load<SavedGame>(StoreName) is not { MyShots: not null, EnemyShots: not null } saved
            || !Fleet.IsValid(saved.EnemyFleet) || (saved.MyFleet is not null && !Fleet.IsValid(saved.MyFleet))) return;
        _game = saved;
        lock (_lock) ThinkIfNeeded();
    }

    private static (bool? Won, string? Reason) Result(SavedGame g) =>
        Fleet.IsDestroyed(Fleet.Judge(g.EnemyFleet, g.MyShots)) ? (true, "sunk")
        : g.MyFleet is not null && Fleet.IsDestroyed(Fleet.Judge(g.MyFleet, g.EnemyShots)) ? (false, "sunk")
        : g.Resigned ? (false, "resignation") : (null, null);

    private static bool PlayersTurn(SavedGame g) => g.MyFleet is not null && Result(g).Reason is null && g.MyShots.Count == g.EnemyShots.Count;

    public BattleView? Snapshot()
    {
        lock (_lock)
        {
            if (_game is not { } g) return null;
            var (won, reason) = Result(g);
            return BattleView.From(g.Id, $"Computer ({g.Level})", g.MyFleet, true, g.MyShots, Fleet.Judge(g.EnemyFleet, g.MyShots), g.EnemyShots,
                PlayersTurn(g), won, reason, reason is null ? null : g.EnemyFleet) with { Level = g.Level.ToString() };
        }
    }

    public void Start(Level level)
    {
        lock (_lock)
        {
            _game = new SavedGame(Guid.NewGuid(), Enum.IsDefined(level) ? level : Level.Medium, null, Fleet.Random(Random.Shared), [], [], false);
            _store.Save(StoreName, _game);
        }
        _signal.Notify();
    }

    public string? Place(Ship[] fleet) => Change("The ships can't be placed like that.", g =>
        g.MyFleet is null && Result(g).Reason is null && Fleet.IsValid(fleet) ? g with { MyFleet = fleet } : null);

    public string? Shoot(int cell) => Change("You can't fire there now.", g =>
    {
        if (!PlayersTurn(g) || cell is < 0 or >= Fleet.Cells || g.MyShots.Contains(cell)) return null;
        g.MyShots.Add(cell);
        return g;
    });

    public void Resign() => Change("", g => Result(g).Reason is null ? g with { Resigned = true } : null);

    private string? Change(string error, Func<SavedGame, SavedGame?> change)
    {
        lock (_lock)
        {
            if (_game is null || change(_game) is not { } next) return error;
            _game = next;
            _store.Save(StoreName, _game);
            ThinkIfNeeded();
        }
        _signal.Notify();
        return null;
    }

    private void ThinkIfNeeded()
    {
        if (_thinking || _game is not { MyFleet: not null } g || Result(g).Reason is not null || PlayersTurn(g)) return;
        _thinking = true;
        _ = Task.Run(async () =>
        {
            // A short pause lets the player see the result of their own shot first.
            await Task.Delay(800);
            lock (_lock)
            {
                _thinking = false;
                // The player may have resigned or started a new game in the meantime.
                if (_game is not { MyFleet: { } fleet } now || now.Id != g.Id || Result(now).Reason is not null)
                {
                    ThinkIfNeeded();
                    return;
                }
                try { now.EnemyShots.Add(Gunner.ChooseShot(now.Level, now.EnemyShots, Fleet.Judge(fleet, now.EnemyShots), Random.Shared)); }
                catch (Exception e) { _logger.LogError(e, "The computer opponent failed to shoot."); return; }
                _store.Save(StoreName, _game);
            }
            _signal.Notify();
        });
    }
}
