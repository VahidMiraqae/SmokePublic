using System.Diagnostics;
using System.Numerics;
using Smoke.Games.Chess;

namespace Smoke.Games.ConnectFour;

/// <summary>
/// Computer opponent: alpha-beta search on bitboards. Each column takes seven bits, the lowest being the bottom cell and
/// the seventh always empty, so that shifted patterns don't run over into the next column.
/// </summary>
public sealed class Dropper
{
    private const int Infinity = 10000, Win = 1000, TableSize = 1 << 18;
    private const int H = Four.Rows + 1;
    private static readonly int[] CentreFirst = [3, 2, 4, 1, 5, 0, 6];
    private static readonly ulong Board = Enumerable.Range(0, Four.Columns).Aggregate(0UL, (b, c) => b | ColumnMask(c));

    private enum Bound : byte { None, Exact, Lower, Upper }
    private readonly record struct Entry(ulong Key, short Score, sbyte Depth, Bound Bound);

    private sealed class TimeUp : Exception;

    private readonly Entry[] _table = new Entry[TableSize];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly TimeSpan _budget;
    private long _nodes;

    private Dropper(TimeSpan budget) => _budget = budget;

    private static ulong Bottom(int column) => 1UL << (column * H);
    private static ulong ColumnMask(int column) => ((1UL << Four.Rows) - 1) << (column * H);

    /// <param name="drops">A game that is not over.</param>
    /// <param name="budget">Thinking time for Hard.</param>
    public static int ChooseColumn(Level level, IReadOnlyList<int> drops, Random random, TimeSpan? budget = null)
    {
        // "mine" are the discs of the side to move, "all" those of both.
        ulong mine = 0, all = 0;
        foreach (var column in drops)
        {
            mine ^= all;
            all |= all + Bottom(column);
        }

        var open = Enumerable.Range(0, Four.Columns).Where(c => CanPlay(all, c)).OrderBy(c => Math.Abs(c - 3)).ThenBy(_ => random.Next()).ToList();
        foreach (var column in open) if (Wins(mine, all, column)) return column;
        // Easy looks for its own win but often overlooks everything else.
        if (level == Level.Easy && random.Next(2) == 0) return open[random.Next(open.Count)];

        var search = new Dropper(budget ?? TimeSpan.FromSeconds(1.2));
        var best = open[0];
        var left = Four.Cells - drops.Count;
        var (from, to) = level switch { Level.Easy => (1, 1), Level.Medium => (4, 4), _ => (1, left) };
        try
        {
            for (var depth = from; depth <= to; depth++)
            {
                var bestScore = -Infinity;
                var bestHere = open[0];
                foreach (var column in open)
                {
                    var score = -search.Search(mine ^ all, all | (all + Bottom(column)), drops.Count + 1, depth - 1, -Infinity, -bestScore);
                    if (score > bestScore) (bestScore, bestHere) = (score, column);
                }
                best = bestHere;
                // Searched first next time, which makes the deeper search much faster.
                open.Remove(best);
                open.Insert(0, best);
                if (Math.Abs(bestScore) > Win / 2) break;
            }
        }
        catch (TimeUp) { }
        return best;
    }

    /// <summary>The score for the side to move. Wins count more the sooner they come.</summary>
    private int Search(ulong mine, ulong all, int played, int depth, int alpha, int beta)
    {
        if ((++_nodes & 4095) == 0 && _clock.Elapsed > _budget) throw new TimeUp();
        if (played == Four.Cells) return 0;
        foreach (var column in CentreFirst) if (CanPlay(all, column) && Wins(mine, all, column)) return Win - played;
        if (depth <= 0) return BitOperations.PopCount(Threats(mine, all)) - BitOperations.PopCount(Threats(mine ^ all, all));

        // Unique, because adding the two marks the height of each column.
        var key = mine + all;
        ref var entry = ref _table[(key * 0x9E3779B97F4A7C15UL) >> 46];
        if (entry.Bound != Bound.None && entry.Key == key && entry.Depth >= depth
            && (entry.Bound == Bound.Exact || (entry.Bound == Bound.Lower ? entry.Score >= beta : entry.Score <= alpha))) return entry.Score;

        var (best, original) = (-Infinity, alpha);
        foreach (var column in CentreFirst)
        {
            if (!CanPlay(all, column)) continue;
            best = Math.Max(best, -Search(mine ^ all, all | (all + Bottom(column)), played + 1, depth - 1, -beta, -alpha));
            alpha = Math.Max(alpha, best);
            if (alpha >= beta) break;
        }
        entry = new Entry(key, (short)best, (sbyte)depth, best >= beta ? Bound.Lower : best > original ? Bound.Exact : Bound.Upper);
        return best;
    }

    private static bool CanPlay(ulong all, int column) => (all & (Bottom(column) << (Four.Rows - 1))) == 0;

    private static bool Wins(ulong mine, ulong all, int column) => (Threats(mine, all) & (all + Bottom(column)) & ColumnMask(column)) != 0;

    /// <summary>Empty cells that would complete a row of four.</summary>
    private static ulong Threats(ulong p, ulong all)
    {
        var result = (p << 1) & (p << 2) & (p << 3);
        foreach (var step in (ReadOnlySpan<int>)[H, H - 1, H + 1])
        {
            var pair = (p << step) & (p << (2 * step));
            result |= pair & ((p << (3 * step)) | (p >> step));
            pair = (p >> step) & (p >> (2 * step));
            result |= pair & ((p << step) | (p >> (3 * step)));
        }
        return result & (Board ^ all);
    }
}
