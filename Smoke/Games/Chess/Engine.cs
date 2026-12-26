using System.Diagnostics;

namespace Smoke.Games.Chess;

public enum Level { Easy, Medium, Hard }

/// <summary>Computer opponent: iterative-deepening alpha-beta with quiescence search and a transposition table.</summary>
public sealed class Engine
{
    private const int Infinity = 32000, Mate = 30000, MateZone = 29000, MaxPly = 64;
    private const int TableSize = 1 << 19;

    private static readonly int[] Values = [0, 100, 320, 330, 500, 900, 0];

    // Piece-square tables, written as seen from white with rank 8 on the first row.
    private static readonly int[][] Tables =
    [
        [],
        [0,0,0,0,0,0,0,0, 50,50,50,50,50,50,50,50, 10,10,20,30,30,20,10,10, 5,5,10,25,25,10,5,5,
         0,0,0,20,20,0,0,0, 5,-5,-10,0,0,-10,-5,5, 5,10,10,-20,-20,10,10,5, 0,0,0,0,0,0,0,0],
        [-50,-40,-30,-30,-30,-30,-40,-50, -40,-20,0,0,0,0,-20,-40, -30,0,10,15,15,10,0,-30, -30,5,15,20,20,15,5,-30,
         -30,0,15,20,20,15,0,-30, -30,5,10,15,15,10,5,-30, -40,-20,0,5,5,0,-20,-40, -50,-40,-30,-30,-30,-30,-40,-50],
        [-20,-10,-10,-10,-10,-10,-10,-20, -10,0,0,0,0,0,0,-10, -10,0,5,10,10,5,0,-10, -10,5,5,10,10,5,5,-10,
         -10,0,10,10,10,10,0,-10, -10,10,10,10,10,10,10,-10, -10,5,0,0,0,0,5,-10, -20,-10,-10,-10,-10,-10,-10,-20],
        [0,0,0,0,0,0,0,0, 5,10,10,10,10,10,10,5, -5,0,0,0,0,0,0,-5, -5,0,0,0,0,0,0,-5,
         -5,0,0,0,0,0,0,-5, -5,0,0,0,0,0,0,-5, -5,0,0,0,0,0,0,-5, 0,0,0,5,5,0,0,0],
        [-20,-10,-10,-5,-5,-10,-10,-20, -10,0,0,0,0,0,0,-10, -10,0,5,5,5,5,0,-10, -5,0,5,5,5,5,0,-5,
         0,0,5,5,5,5,0,-5, -10,5,5,5,5,5,0,-10, -10,0,5,0,0,0,0,-10, -20,-10,-10,-5,-5,-10,-10,-20],
        [-30,-40,-40,-50,-50,-40,-40,-30, -30,-40,-40,-50,-50,-40,-40,-30, -30,-40,-40,-50,-50,-40,-40,-30, -30,-40,-40,-50,-50,-40,-40,-30,
         -20,-30,-30,-40,-40,-30,-30,-20, -10,-20,-20,-20,-20,-20,-20,-10, 20,20,0,0,0,0,20,20, 20,30,10,0,0,10,30,20],
    ];
    private static readonly int[] KingEndgame =
        [-50,-40,-30,-20,-20,-30,-40,-50, -30,-20,-10,0,0,-10,-20,-30, -30,-10,20,30,30,20,-10,-30, -30,-10,30,40,40,30,-10,-30,
         -30,-10,30,40,40,30,-10,-30, -30,-10,20,30,30,20,-10,-30, -30,-30,0,0,0,0,-30,-30, -50,-30,-30,-30,-30,-30,-30,-50];

    private enum Bound : byte { None, Exact, Lower, Upper }
    private readonly record struct Entry(ulong Key, Move Best, short Score, sbyte Depth, Bound Bound);

    private readonly Entry[] _table = new Entry[TableSize];
    private readonly List<Move>[] _buffers = [.. Enumerable.Range(0, MaxPly + 1).Select(_ => new List<Move>(64))];
    private readonly Move[,] _killers = new Move[MaxPly + 1, 2];
    private readonly List<ulong> _history = [];
    private readonly Position _position;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly TimeSpan _budget;
    private readonly CancellationToken _cancel;
    private long _nodes;

    private Engine(ChessGame game, TimeSpan budget, CancellationToken cancel)
    {
        _position = Position.FromFen(game.Fen);
        _history.AddRange(game.Hashes);
        _history[^1] = _position.Hash;
        _budget = budget;
        _cancel = cancel;
    }

    public static Move ChooseMove(ChessGame game, Level level, CancellationToken cancel = default) => level switch
    {
        Level.Easy => new Engine(game, TimeSpan.FromSeconds(5), cancel).NoisyMove(1, 120),
        Level.Medium => new Engine(game, TimeSpan.FromSeconds(5), cancel).NoisyMove(3, 25),
        _ => new Engine(game, TimeSpan.FromSeconds(2), cancel).BestMove(),
    };

    private sealed class SearchStopped : Exception;

    /// <summary>Weaker play: scores every move at a shallow depth, then blurs the scores so it makes human-like mistakes.</summary>
    private Move NoisyMove(int depth, int noise)
    {
        var moves = _position.LegalMoves();
        var best = moves[0];
        var bestScore = int.MinValue;
        try
        {
            foreach (var move in moves)
            {
                var undo = _position.Make(move);
                _history.Add(_position.Hash);
                var score = -Search(depth - 1, 1, -Infinity, Infinity);
                _history.RemoveAt(_history.Count - 1);
                _position.Unmake(move, undo);
                if (score < MateZone) score += Random.Shared.Next(-noise, noise + 1);
                if (score > bestScore) (best, bestScore) = (move, score);
            }
        }
        catch (SearchStopped) { _cancel.ThrowIfCancellationRequested(); }
        return best;
    }

    private Move BestMove()
    {
        var moves = _position.LegalMoves();
        // Shuffled so that equally good moves vary from game to game.
        Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(moves));
        var best = moves[0];
        if (moves.Count == 1) return best;
        try
        {
            for (var depth = 1; depth < MaxPly / 2; depth++)
            {
                int alpha = -Infinity;
                var bestHere = moves[0];
                foreach (var move in moves)
                {
                    var undo = _position.Make(move);
                    _history.Add(_position.Hash);
                    var score = -Search(depth - 1, 1, -Infinity, -alpha);
                    _history.RemoveAt(_history.Count - 1);
                    _position.Unmake(move, undo);
                    // The best move of the previous depth comes first, so a partial iteration is still usable.
                    if (score > alpha) (alpha, bestHere, best) = (score, move, move);
                }
                moves.Remove(bestHere);
                moves.Insert(0, bestHere);
                if (Math.Abs(alpha) > MateZone || _clock.Elapsed > _budget / 2) break;
            }
        }
        catch (SearchStopped) { _cancel.ThrowIfCancellationRequested(); }
        return best;
    }

    private int Search(int depth, int ply, int alpha, int beta)
    {
        CheckTime();
        if (IsDraw()) return 0;
        var inCheck = _position.InCheck();
        if (inCheck) depth++;
        if (depth <= 0 || ply >= MaxPly) return Quiesce(ply, alpha, beta);

        ref var entry = ref _table[_position.Hash & (TableSize - 1)];
        var tableMove = default(Move);
        if (entry.Bound != Bound.None && entry.Key == _position.Hash)
        {
            tableMove = entry.Best;
            if (entry.Depth >= depth)
            {
                var stored = entry.Score > MateZone ? entry.Score - ply : entry.Score < -MateZone ? entry.Score + ply : entry.Score;
                if (entry.Bound == Bound.Exact
                    || (entry.Bound == Bound.Lower && stored >= beta)
                    || (entry.Bound == Bound.Upper && stored <= alpha)) return stored;
            }
        }

        var moves = _buffers[ply];
        moves.Clear();
        _position.GenerateMoves(moves, capturesOnly: false);
        Order(moves, tableMove, ply);

        var originalAlpha = alpha;
        var best = -Infinity;
        var bestMove = default(Move);
        foreach (var move in moves)
        {
            var quiet = !_position.IsCapture(move);
            var undo = _position.Make(move);
            if (_position.LeftKingInCheck()) { _position.Unmake(move, undo); continue; }
            _history.Add(_position.Hash);
            var score = -Search(depth - 1, ply + 1, -beta, -alpha);
            _history.RemoveAt(_history.Count - 1);
            _position.Unmake(move, undo);

            if (score > best) (best, bestMove) = (score, move);
            if (score > alpha) alpha = score;
            if (alpha < beta) continue;
            if (quiet && _killers[ply, 0] != move) (_killers[ply, 1], _killers[ply, 0]) = (_killers[ply, 0], move);
            break;
        }
        if (best == -Infinity) return inCheck ? -Mate + ply : 0;

        var toStore = best > MateZone ? best + ply : best < -MateZone ? best - ply : best;
        var bound = best >= beta ? Bound.Lower : best > originalAlpha ? Bound.Exact : Bound.Upper;
        entry = new Entry(_position.Hash, bestMove, (short)toStore, (sbyte)depth, bound);
        return best;
    }

    private int Quiesce(int ply, int alpha, int beta)
    {
        CheckTime();
        var standPat = Evaluate();
        if (standPat >= beta || ply >= MaxPly) return standPat;
        if (standPat > alpha) alpha = standPat;

        var moves = _buffers[ply];
        moves.Clear();
        _position.GenerateMoves(moves, capturesOnly: true);
        Order(moves, default, ply);
        var best = standPat;
        foreach (var move in moves)
        {
            var undo = _position.Make(move);
            if (_position.LeftKingInCheck()) { _position.Unmake(move, undo); continue; }
            var score = -Quiesce(ply + 1, -beta, -alpha);
            _position.Unmake(move, undo);
            if (score > best) best = score;
            if (score > alpha) alpha = score;
            if (alpha >= beta) break;
        }
        return best;
    }

    private void CheckTime()
    {
        if ((++_nodes & 1023) == 0 && (_clock.Elapsed > _budget || _cancel.IsCancellationRequested)) throw new SearchStopped();
    }

    private bool IsDraw()
    {
        if (_position.HalfmoveClock >= 100 || _position.HasInsufficientMaterial()) return true;
        var oldest = Math.Max(0, _history.Count - 1 - _position.HalfmoveClock);
        for (var i = _history.Count - 3; i >= oldest; i -= 2)
            if (_history[i] == _position.Hash) return true;
        return false;
    }

    private void Order(List<Move> moves, Move tableMove, int ply)
    {
        Span<int> scores = stackalloc int[moves.Count];
        for (var i = 0; i < moves.Count; i++)
        {
            var move = moves[i];
            int score = move.Promo * 1000;
            if (move == tableMove) score = 1_000_000;
            else if (_position.IsCapture(move))
                score += 100_000 + Values[Math.Abs(_position[move.To])] * 10 - Values[Math.Abs(_position[move.From])];
            else if (move == _killers[ply, 0]) score += 50_000;
            else if (move == _killers[ply, 1]) score += 49_000;
            scores[i] = -score;
        }
        scores.Sort(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(moves));
    }

    /// <summary>Material plus piece placement, in centipawns, from the side to move.</summary>
    private int Evaluate()
    {
        int score = 0, heavy = 0, whiteKing = 0, blackKing = 0;
        var board = _position.Board;
        for (var s = 0; s < 64; s++)
        {
            int piece = board[s];
            if (piece == 0) continue;
            if (piece == Piece.King) { whiteKing = s; continue; }
            if (piece == -Piece.King) { blackKing = s; continue; }
            var type = Math.Abs(piece);
            if (type != Piece.Pawn) heavy += Values[type];
            score += piece > 0 ? Values[type] + Tables[type][s ^ 56] : -(Values[type] + Tables[type][s]);
        }
        var kingTable = heavy <= 2600 ? KingEndgame : Tables[Piece.King];
        score += kingTable[whiteKing ^ 56] - kingTable[blackKing];
        return _position.WhiteToMove ? score : -score;
    }
}
