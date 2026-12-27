using System.Text;

namespace Smoke.Games.Chess;

/// <summary>Winner is "white", "black" or null for a draw or an unfinished game.</summary>
public sealed record GameResult(string? Winner, string Reason);

/// <summary>A game from the starting position, with its history and the outcomes the board itself decides.</summary>
public sealed class ChessGame
{
    private readonly Position _position = Position.FromFen(Position.StartFen);
    private readonly List<Move> _moves = [];
    private readonly List<string> _san = [];
    private readonly List<string> _fens = [Position.StartFen];
    private readonly List<ulong> _hashes;
    private List<Move> _legal;

    public ChessGame()
    {
        _hashes = [_position.Hash];
        _legal = _position.LegalMoves();
    }

    public IReadOnlyList<Move> Moves => _moves;
    public IReadOnlyList<string> San => _san;
    public IReadOnlyList<string> Fens => _fens;
    public IReadOnlyList<ulong> Hashes => _hashes;
    public IReadOnlyList<Move> LegalMoves => _legal;
    public bool WhiteToMove => _position.WhiteToMove;
    public bool InCheck => _position.InCheck();
    public string Fen => _fens[^1];
    public GameResult? Outcome { get; private set; }

    public static ChessGame Replay(IEnumerable<string> moves)
    {
        var game = new ChessGame();
        foreach (var move in moves)
            if (!game.TryMove(move)) throw new InvalidOperationException($"Illegal move {move}.");
        return game;
    }

    /// <summary>Plays a move in UCI notation (e2e4, e7e8q). Returns false when it is not legal here.</summary>
    public bool TryMove(string uci)
    {
        if (Outcome is not null) return false;
        var index = _legal.FindIndex(m => m.ToString() == uci);
        if (index < 0) return false;

        var move = _legal[index];
        var san = SanWithoutSuffix(move);
        _position.Make(move);
        _moves.Add(move);
        _hashes.Add(_position.Hash);
        _legal = _position.LegalMoves();
        var check = _position.InCheck();
        _san.Add(san + (!check ? "" : _legal.Count == 0 ? "#" : "+"));
        _fens.Add(_position.ToFen());
        Outcome = FindOutcome(check);
        return true;
    }

    private GameResult? FindOutcome(bool check)
    {
        if (_legal.Count == 0)
            return check ? new GameResult(WhiteToMove ? "black" : "white", "checkmate") : new GameResult(null, "stalemate");
        if (_position.HasInsufficientMaterial()) return new GameResult(null, "insufficient material");
        if (_hashes.Count(h => h == _position.Hash) >= 3) return new GameResult(null, "threefold repetition");
        if (_position.HalfmoveClock >= 100) return new GameResult(null, "the fifty-move rule");
        return null;
    }

    private string SanWithoutSuffix(Move move)
    {
        var type = Math.Abs(_position[move.From]);
        if (type == Piece.King && Math.Abs(move.To - move.From) == 2) return move.To > move.From ? "O-O" : "O-O-O";

        var sb = new StringBuilder();
        var capture = _position.IsCapture(move);
        var from = Position.SquareName(move.From);
        if (type == Piece.Pawn)
        {
            if (capture) sb.Append(from[0]);
        }
        else
        {
            sb.Append(Piece.Letters[type]);
            var rivals = _legal.Where(m => m.To == move.To && m.From != move.From && _position[m.From] == _position[move.From]).ToList();
            if (rivals.Count > 0)
            {
                if (rivals.All(m => (m.From & 7) != (move.From & 7))) sb.Append(from[0]);
                else if (rivals.All(m => m.From >> 3 != move.From >> 3)) sb.Append(from[1]);
                else sb.Append(from);
            }
        }
        if (capture) sb.Append('x');
        sb.Append(Position.SquareName(move.To));
        if (move.Promo != 0) sb.Append('=').Append(Piece.Letters[move.Promo]);
        return sb.ToString();
    }
}
