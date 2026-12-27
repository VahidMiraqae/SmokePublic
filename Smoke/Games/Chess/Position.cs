using System.Text;

namespace Smoke.Games.Chess;

/// <summary>Piece codes: positive is white, negative is black, 0 is an empty square.</summary>
public static class Piece
{
    public const int Pawn = 1, Knight = 2, Bishop = 3, Rook = 4, Queen = 5, King = 6;
    public const string Letters = " PNBRQK";
}

/// <summary>Squares run from 0 (a1) to 63 (h8). Promo is a piece type, or 0.</summary>
public readonly record struct Move(byte From, byte To, byte Promo = 0)
{
    public override string ToString() =>
        Position.SquareName(From) + Position.SquareName(To) + (Promo == 0 ? "" : char.ToLowerInvariant(Piece.Letters[Promo]).ToString());
}

public readonly record struct Undo(sbyte Moved, sbyte Captured, byte CapturedSquare, byte Castling, sbyte EnPassant, int HalfmoveClock, ulong Hash);

/// <summary>Mutable board with make/unmake, legal move generation and an incremental Zobrist hash.</summary>
public sealed class Position
{
    public const string StartFen = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    private const byte WhiteShort = 1, WhiteLong = 2, BlackShort = 4, BlackLong = 8;

    private static readonly (int File, int Rank)[] KnightSteps = [(1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2)];
    private static readonly (int File, int Rank)[] Diagonals = [(1, 1), (1, -1), (-1, -1), (-1, 1)];
    private static readonly (int File, int Rank)[] Straights = [(0, 1), (1, 0), (0, -1), (-1, 0)];
    private static readonly byte[][] KnightTargets = BuildSteps(KnightSteps);
    private static readonly byte[][] KingTargets = BuildSteps([.. Diagonals, .. Straights]);
    private static readonly byte[][][] DiagonalRays = BuildRays(Diagonals);
    private static readonly byte[][][] StraightRays = BuildRays(Straights);
    private static readonly byte[] PromotionPieces = [Piece.Queen, Piece.Knight, Piece.Rook, Piece.Bishop];

    private static readonly ulong[,] PieceKeys = new ulong[13, 64];
    private static readonly ulong[] CastlingKeys = new ulong[16];
    private static readonly ulong[] EnPassantKeys = new ulong[8];
    private static readonly ulong SideKey;

    private readonly sbyte[] _board = new sbyte[64];
    private readonly int[] _kings = new int[2];
    private byte _castling;
    private sbyte _enPassant = -1;
    private int _fullmove = 1;

    static Position()
    {
        var random = new Random(20240607);
        for (var p = 0; p < 13; p++)
            for (var s = 0; s < 64; s++)
                PieceKeys[p, s] = (ulong)random.NextInt64(long.MinValue, long.MaxValue);
        for (var i = 0; i < 16; i++) CastlingKeys[i] = (ulong)random.NextInt64(long.MinValue, long.MaxValue);
        for (var i = 0; i < 8; i++) EnPassantKeys[i] = (ulong)random.NextInt64(long.MinValue, long.MaxValue);
        SideKey = (ulong)random.NextInt64(long.MinValue, long.MaxValue);
    }

    public bool WhiteToMove { get; private set; } = true;
    public int HalfmoveClock { get; private set; }
    public ulong Hash { get; private set; }
    public ReadOnlySpan<sbyte> Board => _board;
    public int this[int square] => _board[square];

    public static string SquareName(int square) => $"{(char)('a' + (square & 7))}{(char)('1' + (square >> 3))}";

    public static Position FromFen(string fen)
    {
        var parts = fen.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var position = new Position();
        int rank = 7, file = 0;
        foreach (var c in parts[0])
        {
            if (c == '/') { rank--; file = 0; }
            else if (char.IsAsciiDigit(c)) file += c - '0';
            else
            {
                var type = Piece.Letters.IndexOf(char.ToUpperInvariant(c));
                if (type < 1) throw new FormatException($"Unknown piece '{c}' in FEN.");
                var square = rank * 8 + file++;
                position._board[square] = (sbyte)(char.IsUpper(c) ? type : -type);
                if (type == Piece.King) position._kings[char.IsUpper(c) ? 0 : 1] = square;
            }
        }
        position.WhiteToMove = parts[1] == "w";
        if (parts[2].Contains('K')) position._castling |= WhiteShort;
        if (parts[2].Contains('Q')) position._castling |= WhiteLong;
        if (parts[2].Contains('k')) position._castling |= BlackShort;
        if (parts[2].Contains('q')) position._castling |= BlackLong;
        if (parts[3] != "-") position._enPassant = (sbyte)((parts[3][1] - '1') * 8 + parts[3][0] - 'a');
        if (parts.Length > 4) position.HalfmoveClock = int.Parse(parts[4]);
        if (parts.Length > 5) position._fullmove = int.Parse(parts[5]);
        position.Hash = position.ComputeHash();
        return position;
    }

    public string ToFen()
    {
        var sb = new StringBuilder();
        for (var rank = 7; rank >= 0; rank--)
        {
            var empty = 0;
            for (var file = 0; file < 8; file++)
            {
                int piece = _board[rank * 8 + file];
                if (piece == 0) { empty++; continue; }
                if (empty > 0) { sb.Append(empty); empty = 0; }
                var letter = Piece.Letters[Math.Abs(piece)];
                sb.Append(piece > 0 ? letter : char.ToLowerInvariant(letter));
            }
            if (empty > 0) sb.Append(empty);
            if (rank > 0) sb.Append('/');
        }
        sb.Append(WhiteToMove ? " w " : " b ");
        if (_castling == 0) sb.Append('-');
        if ((_castling & WhiteShort) != 0) sb.Append('K');
        if ((_castling & WhiteLong) != 0) sb.Append('Q');
        if ((_castling & BlackShort) != 0) sb.Append('k');
        if ((_castling & BlackLong) != 0) sb.Append('q');
        sb.Append(' ').Append(_enPassant < 0 ? "-" : SquareName(_enPassant));
        return sb.Append(' ').Append(HalfmoveClock).Append(' ').Append(_fullmove).ToString();
    }

    public bool IsCapture(Move move) =>
        _board[move.To] != 0 || (Math.Abs(_board[move.From]) == Piece.Pawn && (move.From & 7) != (move.To & 7));

    public bool InCheck() => IsAttacked(_kings[WhiteToMove ? 0 : 1], !WhiteToMove);

    public List<Move> LegalMoves()
    {
        var pseudo = new List<Move>(64);
        GenerateMoves(pseudo, capturesOnly: false);
        var legal = new List<Move>(pseudo.Count);
        foreach (var move in pseudo)
        {
            var undo = Make(move);
            if (!LeftKingInCheck()) legal.Add(move);
            Unmake(move, undo);
        }
        return legal;
    }

    /// <summary>After <see cref="Make"/>: true when the side that just moved left its own king attacked.</summary>
    public bool LeftKingInCheck() => IsAttacked(_kings[WhiteToMove ? 1 : 0], WhiteToMove);

    public Undo Make(Move move)
    {
        int moved = _board[move.From];
        var white = moved > 0;
        var type = Math.Abs(moved);
        int capturedSquare = move.To;
        if (type == Piece.Pawn && _board[move.To] == 0 && (move.From & 7) != (move.To & 7))
            capturedSquare = move.To + (white ? -8 : 8);

        var undo = new Undo((sbyte)moved, _board[capturedSquare], (byte)capturedSquare, _castling, _enPassant, HalfmoveClock, Hash);

        if (undo.Captured != 0) Clear(capturedSquare);
        Clear(move.From);
        Put(move.To, move.Promo == 0 ? moved : white ? move.Promo : -move.Promo);

        if (type == Piece.King)
        {
            _kings[white ? 0 : 1] = move.To;
            if (move.To - move.From == 2) { Clear(move.To + 1); Put(move.To - 1, white ? Piece.Rook : -Piece.Rook); }
            else if (move.From - move.To == 2) { Clear(move.To - 2); Put(move.To + 1, white ? Piece.Rook : -Piece.Rook); }
        }

        Hash ^= CastlingKeys[_castling];
        _castling &= (byte)(CastlingMask(move.From) & CastlingMask(move.To));
        Hash ^= CastlingKeys[_castling];

        if (_enPassant >= 0) Hash ^= EnPassantKeys[_enPassant & 7];
        _enPassant = -1;
        // Only recorded when an enemy pawn stands ready to capture, so repetition detection stays accurate.
        if (type == Piece.Pawn && Math.Abs(move.To - move.From) == 16)
        {
            var enemyPawn = white ? -Piece.Pawn : Piece.Pawn;
            var file = move.To & 7;
            if ((file > 0 && _board[move.To - 1] == enemyPawn) || (file < 7 && _board[move.To + 1] == enemyPawn))
            {
                _enPassant = (sbyte)((move.From + move.To) / 2);
                Hash ^= EnPassantKeys[file];
            }
        }

        HalfmoveClock = type == Piece.Pawn || undo.Captured != 0 ? 0 : HalfmoveClock + 1;
        if (!white) _fullmove++;
        WhiteToMove = !WhiteToMove;
        Hash ^= SideKey;
        return undo;
    }

    public void Unmake(Move move, Undo undo)
    {
        WhiteToMove = !WhiteToMove;
        var white = WhiteToMove;
        if (!white) _fullmove--;
        _board[move.To] = 0;
        _board[move.From] = undo.Moved;
        if (undo.Captured != 0) _board[undo.CapturedSquare] = undo.Captured;
        if (Math.Abs(undo.Moved) == Piece.King)
        {
            _kings[white ? 0 : 1] = move.From;
            var rook = (sbyte)(white ? Piece.Rook : -Piece.Rook);
            if (move.To - move.From == 2) { _board[move.To - 1] = 0; _board[move.To + 1] = rook; }
            else if (move.From - move.To == 2) { _board[move.To + 1] = 0; _board[move.To - 2] = rook; }
        }
        _castling = undo.Castling;
        _enPassant = undo.EnPassant;
        HalfmoveClock = undo.HalfmoveClock;
        Hash = undo.Hash;
    }

    /// <summary>Adds pseudo-legal moves; callers must reject those that leave their own king in check.</summary>
    public void GenerateMoves(List<Move> moves, bool capturesOnly)
    {
        for (var from = 0; from < 64; from++)
        {
            int piece = _board[from];
            if (piece == 0 || piece > 0 != WhiteToMove) continue;
            switch (Math.Abs(piece))
            {
                case Piece.Pawn: PawnMoves(moves, from, capturesOnly); break;
                case Piece.Knight: StepMoves(moves, from, KnightTargets[from], capturesOnly); break;
                case Piece.Bishop: SlideMoves(moves, from, DiagonalRays[from], capturesOnly); break;
                case Piece.Rook: SlideMoves(moves, from, StraightRays[from], capturesOnly); break;
                case Piece.Queen:
                    SlideMoves(moves, from, DiagonalRays[from], capturesOnly);
                    SlideMoves(moves, from, StraightRays[from], capturesOnly);
                    break;
                case Piece.King:
                    StepMoves(moves, from, KingTargets[from], capturesOnly);
                    if (!capturesOnly) CastlingMoves(moves, from);
                    break;
            }
        }
    }

    public bool IsAttacked(int square, bool byWhite)
    {
        var sign = byWhite ? 1 : -1;
        var file = square & 7;
        var pawnRow = square + (byWhite ? -8 : 8);
        if (pawnRow is >= 0 and < 64)
        {
            if (file > 0 && _board[pawnRow - 1] == sign * Piece.Pawn) return true;
            if (file < 7 && _board[pawnRow + 1] == sign * Piece.Pawn) return true;
        }
        foreach (var s in KnightTargets[square]) if (_board[s] == sign * Piece.Knight) return true;
        foreach (var s in KingTargets[square]) if (_board[s] == sign * Piece.King) return true;
        return RayHits(DiagonalRays[square], sign * Piece.Bishop, sign * Piece.Queen)
            || RayHits(StraightRays[square], sign * Piece.Rook, sign * Piece.Queen);
    }

    public bool HasInsufficientMaterial()
    {
        int minors = 0, knights = 0, lightBishops = 0, darkBishops = 0;
        for (var s = 0; s < 64; s++)
        {
            switch (Math.Abs((int)_board[s]))
            {
                case 0 or Piece.King: break;
                case Piece.Knight: minors++; knights++; break;
                case Piece.Bishop:
                    minors++;
                    if ((((s & 7) + (s >> 3)) & 1) == 1) lightBishops++; else darkBishops++;
                    break;
                default: return false;
            }
        }
        return minors <= 1 || (knights == 0 && (lightBishops == 0 || darkBishops == 0));
    }

    private bool RayHits(byte[][] rays, int slider, int queen)
    {
        foreach (var ray in rays)
            foreach (var s in ray)
            {
                int piece = _board[s];
                if (piece == 0) continue;
                if (piece == slider || piece == queen) return true;
                break;
            }
        return false;
    }

    private void PawnMoves(List<Move> moves, int from, bool capturesOnly)
    {
        var forward = WhiteToMove ? 8 : -8;
        var startRank = WhiteToMove ? 1 : 6;
        var file = from & 7;
        var one = from + forward;
        if (_board[one] == 0)
        {
            var promotes = one >> 3 is 0 or 7;
            if (!capturesOnly || promotes) AddPawnMove(moves, from, one);
            if (!capturesOnly && from >> 3 == startRank && _board[one + forward] == 0)
                moves.Add(new Move((byte)from, (byte)(one + forward)));
        }
        if (file > 0) PawnCapture(moves, from, one - 1);
        if (file < 7) PawnCapture(moves, from, one + 1);
    }

    private void PawnCapture(List<Move> moves, int from, int to)
    {
        int target = _board[to];
        if (target == 0 ? to == _enPassant : target > 0 != WhiteToMove) AddPawnMove(moves, from, to);
    }

    private static void AddPawnMove(List<Move> moves, int from, int to)
    {
        if (to >> 3 is 0 or 7)
            foreach (var promo in PromotionPieces) moves.Add(new Move((byte)from, (byte)to, promo));
        else
            moves.Add(new Move((byte)from, (byte)to));
    }

    private void StepMoves(List<Move> moves, int from, byte[] targets, bool capturesOnly)
    {
        foreach (var to in targets)
        {
            int target = _board[to];
            if (target == 0 ? !capturesOnly : target > 0 != WhiteToMove) moves.Add(new Move((byte)from, to));
        }
    }

    private void SlideMoves(List<Move> moves, int from, byte[][] rays, bool capturesOnly)
    {
        foreach (var ray in rays)
            foreach (var to in ray)
            {
                int target = _board[to];
                if (target == 0) { if (!capturesOnly) moves.Add(new Move((byte)from, to)); continue; }
                if (target > 0 != WhiteToMove) moves.Add(new Move((byte)from, to));
                break;
            }
    }

    private void CastlingMoves(List<Move> moves, int king)
    {
        var (shortRight, longRight) = WhiteToMove ? (WhiteShort, WhiteLong) : (BlackShort, BlackLong);
        if ((_castling & (shortRight | longRight)) == 0 || IsAttacked(king, !WhiteToMove)) return;
        // The destination square is covered by the usual "king left in check" test.
        if ((_castling & shortRight) != 0 && _board[king + 1] == 0 && _board[king + 2] == 0 && !IsAttacked(king + 1, !WhiteToMove))
            moves.Add(new Move((byte)king, (byte)(king + 2)));
        if ((_castling & longRight) != 0 && _board[king - 1] == 0 && _board[king - 2] == 0 && _board[king - 3] == 0 && !IsAttacked(king - 1, !WhiteToMove))
            moves.Add(new Move((byte)king, (byte)(king - 2)));
    }

    private void Clear(int square)
    {
        Hash ^= PieceKeys[_board[square] + 6, square];
        _board[square] = 0;
    }

    private void Put(int square, int piece)
    {
        _board[square] = (sbyte)piece;
        Hash ^= PieceKeys[piece + 6, square];
    }

    private ulong ComputeHash()
    {
        var hash = CastlingKeys[_castling];
        for (var s = 0; s < 64; s++) if (_board[s] != 0) hash ^= PieceKeys[_board[s] + 6, s];
        if (_enPassant >= 0) hash ^= EnPassantKeys[_enPassant & 7];
        return WhiteToMove ? hash : hash ^ SideKey;
    }

    private static int CastlingMask(int square) => square switch
    {
        0 => ~WhiteLong, 4 => ~(WhiteShort | WhiteLong), 7 => ~WhiteShort,
        56 => ~BlackLong, 60 => ~(BlackShort | BlackLong), 63 => ~BlackShort,
        _ => 0xFF,
    };

    private static byte[][] BuildSteps((int File, int Rank)[] steps) =>
        [.. Enumerable.Range(0, 64).Select(s => steps
            .Select(d => (File: (s & 7) + d.File, Rank: (s >> 3) + d.Rank))
            .Where(t => t.File is >= 0 and < 8 && t.Rank is >= 0 and < 8)
            .Select(t => (byte)(t.Rank * 8 + t.File)).ToArray())];

    private static byte[][][] BuildRays((int File, int Rank)[] directions) =>
        [.. Enumerable.Range(0, 64).Select(s => directions.Select(d =>
        {
            var ray = new List<byte>();
            for (int f = (s & 7) + d.File, r = (s >> 3) + d.Rank; f is >= 0 and < 8 && r is >= 0 and < 8; f += d.File, r += d.Rank)
                ray.Add((byte)(r * 8 + f));
            return ray.ToArray();
        }).Where(ray => ray.Length > 0).ToArray())];
}
