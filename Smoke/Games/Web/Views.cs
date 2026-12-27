using Smoke.Games.Battleship;
using Smoke.Games.Chess;
using Smoke.Games.ConnectFour;
using Smoke.Games.Lan;

namespace Smoke.Games.Web;

/// <summary>A game as the browser draws it. LegalMoves is empty unless it is the local player's turn.</summary>
public sealed record GameView(
    string Id, string MyColor, string Turn, string Opponent, string[] Fens, string[] San, string[] Moves, string[] LegalMoves,
    bool InCheck, GameResult? Result, bool Thinking = false, bool CanUndo = false, string? Level = null,
    Guid? OpponentId = null, bool ConnectionLost = false, bool DrawOfferedToMe = false, bool DrawOfferedByMe = false)
{
    public static GameView From(string id, ChessGame chess, bool playsWhite, string opponent, GameResult? result) => new(
        id, playsWhite ? "white" : "black", chess.WhiteToMove ? "white" : "black", opponent,
        [.. chess.Fens], [.. chess.San], [.. chess.Moves.Select(m => m.ToString())],
        result is null && chess.WhiteToMove == playsWhite ? [.. chess.LegalMoves.Select(m => m.ToString())] : [],
        chess.InCheck, result);

    public static GameView ForLan(ChessPeerGame g, bool connectionLost) =>
        From(g.Id.ToString(), g.Chess, g.PlaysFirst, g.OpponentName, g.Result) with
        {
            OpponentId = g.OpponentId,
            ConnectionLost = connectionLost && g.Result is null,
            DrawOfferedToMe = g.DrawOfferedToMe,
            DrawOfferedByMe = g.DrawOfferedByMe,
        };
}

/// <summary>Hit is null while the opponent's answer is still on its way.</summary>
public sealed record ShotView(int Cell, bool? Hit);

/// <summary>
/// A Battleship game as the browser draws it. It never contains the opponent's ships before the game is over.
/// Reason is "sunk", "resignation", "abandoned" or "cheating".
/// </summary>
public sealed record BattleView(
    string Id, string Opponent, string Phase, bool MyTurn, Ship[]? MyFleet, ShotView[] MyShots, ShotView[] EnemyShots,
    int[][] SunkEnemies, int[][] SunkMine, Ship[]? EnemyFleet, bool? Won, string? Reason,
    string? Level = null, Guid? OpponentId = null, bool ConnectionLost = false, bool? Verified = null)
{
    public static BattleView From(
        Guid id, string opponent, Ship[]? myFleet, bool opponentReady, IReadOnlyList<int> myShots, IReadOnlyList<Answer> answersToMe,
        IReadOnlyList<int> enemyShots, bool myTurn, bool? won, string? reason, Ship[]? enemyFleet)
    {
        var mine = myFleet is null ? [] : Fleet.Judge(myFleet, enemyShots);
        return new BattleView(
            id.ToString(), opponent,
            reason is not null ? "over" : myFleet is null ? "placing" : opponentReady ? "battle" : "waiting",
            myTurn, myFleet,
            [.. myShots.Select((c, i) => new ShotView(c, i < answersToMe.Count ? answersToMe[i].Hit : null))],
            [.. enemyShots.Zip(mine, (c, a) => new ShotView(c, a.Hit))],
            [.. answersToMe.Where(a => a.Sunk is not null).Select(a => a.Sunk!)],
            [.. mine.Where(a => a.Sunk is not null).Select(a => a.Sunk!)],
            enemyFleet, won, reason);
    }

    public static BattleView ForLan(BattlePeerGame g, bool connectionLost)
    {
        var result = g.Result;
        return From(g.Id, g.OpponentName, g.MyFleet, g.OpponentReady, g.MyShots, g.AnswersToMe, g.EnemyShots, g.MyTurn,
            result?.Winner is { } winner ? winner == "white" == g.PlaysFirst : null, result?.Reason, g.RevealedFleet) with
        {
            OpponentId = g.OpponentId,
            ConnectionLost = connectionLost && result is null,
            Verified = g.Verified,
        };
    }
}

/// <summary>
/// A Connect Four game as the browser draws it. OpenColumns is empty unless it is the local player's turn.
/// Reason is "line", "full", "resignation" or "abandoned"; Won is null for a draw.
/// </summary>
public sealed record FourView(
    string Id, string Opponent, bool PlaysFirst, int[] Drops, bool MyTurn, int[] OpenColumns, int[]? Line, bool? Won, string? Reason,
    string? Level = null, bool CanUndo = false, Guid? OpponentId = null, bool ConnectionLost = false)
{
    public static FourView From(Guid id, string opponent, bool playsFirst, IReadOnlyList<int> drops, bool myTurn, bool? won, string? reason) => new(
        id.ToString(), opponent, playsFirst, [.. drops], myTurn,
        myTurn ? [.. Enumerable.Range(0, Four.Columns).Where(c => Four.CanDrop(drops, c))] : [],
        Four.Line(drops), won, reason);

    public static FourView ForLan(FourPeerGame g, bool connectionLost)
    {
        var result = g.Result;
        return From(g.Id, g.OpponentName, g.PlaysFirst, g.Drops, g.MyTurn,
            result?.Winner is { } winner ? winner == "white" == g.PlaysFirst : null, result?.Reason) with
        {
            OpponentId = g.OpponentId,
            ConnectionLost = connectionLost && result is null,
        };
    }
}

// The lobby's own lines, named by AppState below and built by Lan/LanService.cs.
public sealed record PeerView(Guid Id, string Name, string Address, string Status);
public sealed record IncomingView(Guid GameId, string From, string MyColor, string Game);
public sealed record LanGameView(Guid Id, string Game, string Opponent, int Moves, bool MyTurn, bool Online, bool Finished);
public sealed record OutgoingView(Guid GameId, Guid PeerId, string To);

public sealed record AppState(
    string Name, PeerView[] Peers, IncomingView[] Incoming, OutgoingView? Outgoing, GameView? Lan, BattleView? LanBattle, FourView? LanFour, LanGameView[] LanGames, bool Busy, GameView? Solo, BattleView? SoloBattle, FourView? SoloFour,
    Notice? Notice, string? DiscoveryError);
