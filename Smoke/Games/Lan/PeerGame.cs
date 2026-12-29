using Smoke.Games.Chess;

namespace Smoke.Games.Lan;

public static class GameKind
{
    public const string Chess = "chess", Battleship = "battleship", ConnectFour = "connectfour";

    public static bool IsKnown(string? kind) => kind is Chess or Battleship or ConnectFour;

    /// <summary>The name a player reads.</summary>
    public static string NameOf(string kind) => kind switch { Battleship => "Battleship", ConnectFour => "Connect Four", _ => "Chess" };
}

/// <summary>A network game on disk. Moves, Mine and Theirs belong to chess; Battle is set for Battleship, Four for Connect Four.</summary>
public sealed record SavedPeerGame(
    Guid Id, string Token, bool PlaysWhite, Guid OpponentId, string OpponentName, Uri OpponentAddress,
    string[]? Moves = null, SideRecord? Mine = null, SideRecord? Theirs = null, SavedBattle? Battle = null, SavedFour? Four = null);

/// <summary>
/// One player's copy of a network game. Both computers hold a copy, both enforce the rules, and they
/// converge by exchanging <see cref="GameSync"/> messages. Not thread-safe; <see cref="LanService"/> locks.
/// In results, "white" stands for the player who goes first, whatever the game.
/// </summary>
public abstract class PeerGame(Guid id, string token, bool playsFirst, Guid opponentId, string opponentName, Uri opponentAddress)
{
    public Guid Id { get; } = id;
    public string Token { get; } = token;
    public bool PlaysFirst { get; } = playsFirst;
    public Guid OpponentId { get; } = opponentId;
    public string OpponentName { get; } = opponentName;
    public Uri OpponentAddress { get; set; } = opponentAddress;
    public bool Abandoned { get; private set; }

    /// <summary>Increases with every local change; the opponent is up to date once it has acknowledged this number.</summary>
    public int Version { get; protected set; } = 1;
    public int AcknowledgedVersion { get; set; }
    public bool Closed { get; set; }
    /// <summary>Whether the page last showed the opponent as offline.</summary>
    public bool ShownOffline { get; set; }
    public bool Syncing { get; set; }
    public DateTime StartedAt { get; private set; } = DateTime.UtcNow;
    public DateTime LastSyncStarted { get; set; }
    public DateTime LastContact { get; set; } = DateTime.UtcNow;

    public abstract string Kind { get; }
    /// <summary>Grows with everything either player does.</summary>
    public abstract int MoveCount { get; }
    public abstract bool MyTurn { get; }
    /// <summary>Derived from the merged record alone, so both computers always reach the same verdict.</summary>
    public abstract GameResult? Result { get; }

    public abstract bool Resign();
    public abstract GameSync ToSync();
    /// <summary>Takes in the opponent's record. Returns false when it breaks the rules or contradicts ours.</summary>
    public abstract bool Merge(GameSync sync, out bool changed);
    public abstract SavedPeerGame ToSaved();

    public void Abandon() => Abandoned = true;

    public static PeerGame Create(string kind, Guid id, string token, bool playsFirst, Guid opponentId, string opponentName, Uri address) =>
        kind switch
        {
            GameKind.Battleship => new BattlePeerGame(id, token, playsFirst, opponentId, opponentName, address),
            GameKind.ConnectFour => new FourPeerGame(id, token, playsFirst, opponentId, opponentName, address),
            _ => new ChessPeerGame(id, token, playsFirst, opponentId, opponentName, address),
        };

    /// <summary>Throws when the saved content is not a legal game.</summary>
    public static PeerGame Restore(SavedPeerGame saved) =>
        saved.Battle is { } battle ? BattlePeerGame.Restore(saved, battle)
        : saved.Four is { } four ? FourPeerGame.Restore(saved, four)
        : ChessPeerGame.RestoreChess(saved);

    protected SavedPeerGame Saved() => new(Id, Token, PlaysFirst, OpponentId, OpponentName, OpponentAddress);

    /// <summary>After a restart the opponent counts as offline until they answer.</summary>
    protected void MarkRestored()
    {
        StartedAt = LastContact = DateTime.MinValue;
        ShownOffline = true;
    }
}
