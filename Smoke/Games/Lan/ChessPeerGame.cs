using Smoke.Games.Chess;

namespace Smoke.Games.Lan;

public sealed class ChessPeerGame(Guid id, string token, bool playsWhite, Guid opponentId, string opponentName, Uri opponentAddress)
    : PeerGame(id, token, playsWhite, opponentId, opponentName, opponentAddress)
{
    public ChessGame Chess { get; private init; } = new();
    public SideRecord Mine { get; private set; } = new();
    public SideRecord Theirs { get; private set; } = new();

    public override string Kind => GameKind.Chess;
    public override int MoveCount => Chess.Moves.Count;
    public override bool MyTurn => Result is null && Chess.WhiteToMove == PlaysFirst;
    public bool DrawOfferedToMe => Result is null && Theirs.Offers > Mine.Answered;
    public bool DrawOfferedByMe => Result is null && Mine.Offers > Theirs.Answered;

    public override GameResult? Result
    {
        get
        {
            if (Chess.Outcome is not null) return Chess.Outcome;
            if (Mine.DrawAccepted || Theirs.DrawAccepted) return new GameResult(null, "agreement");
            var (white, black) = PlaysFirst ? (Mine, Theirs) : (Theirs, Mine);
            if (white.Resigned) return new GameResult("black", "resignation");
            if (black.Resigned) return new GameResult("white", "resignation");
            return Abandoned ? new GameResult(null, "abandoned") : null;
        }
    }

    public bool Move(string uci)
    {
        if (!MyTurn || !Chess.TryMove(uci)) return false;
        // Playing on declines any open draw offer.
        Mine = Mine with { Answered = Theirs.Offers };
        Version++;
        return true;
    }

    public override bool Resign()
    {
        if (Result is not null) return false;
        Mine = Mine with { Resigned = true };
        Version++;
        return true;
    }

    public bool OfferDraw()
    {
        if (Result is not null || DrawOfferedByMe || DrawOfferedToMe) return false;
        Mine = Mine with { Offers = Mine.Offers + 1 };
        Version++;
        return true;
    }

    public bool AnswerDraw(bool accept)
    {
        if (!DrawOfferedToMe) return false;
        Mine = Mine with { Answered = Theirs.Offers, DrawAccepted = accept };
        Version++;
        return true;
    }

    public override GameSync ToSync() => new(Id, Token, MoveList(), Mine);

    public override SavedPeerGame ToSaved() => Saved() with { Moves = MoveList(), Mine = Mine, Theirs = Theirs };

    public static ChessPeerGame RestoreChess(SavedPeerGame s)
    {
        var game = new ChessPeerGame(s.Id, s.Token, s.PlaysWhite, s.OpponentId, s.OpponentName, s.OpponentAddress)
        {
            Chess = ChessGame.Replay(s.Moves!),
            Mine = s.Mine ?? new(),
            Theirs = s.Theirs ?? new(),
        };
        game.MarkRestored();
        return game;
    }

    private string[] MoveList() => [.. Chess.Moves.Select(m => m.ToString())];

    public override bool Merge(GameSync sync, out bool changed)
    {
        changed = false;
        if (sync.Moves is null || sync.Side is null) return false;
        var known = Chess.Moves;
        for (var i = 0; i < Math.Min(known.Count, sync.Moves.Length); i++)
            if (known[i].ToString() != sync.Moves[i]) return false;

        if (sync.Moves.Length > known.Count)
        {
            // The opponent can only ever be one move ahead, and only on their own turn.
            if (sync.Moves.Length != known.Count + 1 || Chess.WhiteToMove == PlaysFirst) return false;
            if (!Chess.TryMove(sync.Moves[^1])) return false;
            changed = true;
        }

        var side = sync.Side;
        // A draw can only be accepted in reply to an offer that we made and that was still open.
        var accepts = side.DrawAccepted && side.Answered > Theirs.Answered && side.Answered <= Mine.Offers;
        var merged = new SideRecord(
            Math.Max(Theirs.Offers, side.Offers),
            Math.Max(Theirs.Answered, Math.Min(side.Answered, Mine.Offers)),
            Theirs.DrawAccepted || accepts,
            Theirs.Resigned || side.Resigned);
        if (merged != Theirs)
        {
            Theirs = merged;
            changed = true;
        }
        return true;
    }
}
