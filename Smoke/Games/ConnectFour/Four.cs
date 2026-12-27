namespace Smoke.Games.ConnectFour;

/// <summary>
/// The rules. A game is the list of columns (0 to 6) in which discs were dropped, in turn.
/// Cells are numbered row by row from the bottom left: row * 7 + column.
/// </summary>
public static class Four
{
    public const int Columns = 7, Rows = 6, Cells = Columns * Rows;

    private static readonly (int Column, int Row)[] Directions = [(1, 0), (0, 1), (1, 1), (1, -1)];

    public static bool CanDrop(IReadOnlyList<int> drops, int column) =>
        column is >= 0 and < Columns && drops.Count(c => c == column) < Rows && Line(drops) is null;

    /// <summary>Whether these drops can have happened in this order, with nothing played after a win.</summary>
    public static bool IsLegal(IReadOnlyList<int>? drops) =>
        drops is { Count: <= Cells } && Enumerable.Range(0, drops.Count).All(i => CanDrop([.. drops.Take(i)], drops[i]));

    /// <summary>The cells of the winning row through the last disc, or null. It can be longer than four.</summary>
    public static int[]? Line(IReadOnlyList<int> drops)
    {
        if (drops.Count < 7) return null;
        var owner = new int[Cells];
        var heights = new int[Columns];
        for (var i = 0; i < drops.Count; i++) owner[heights[drops[i]]++ * Columns + drops[i]] = 1 + i % 2;

        var column = drops[^1];
        var row = heights[column] - 1;
        var player = owner[row * Columns + column];
        bool Mine(int c, int r) => c is >= 0 and < Columns && r is >= 0 and < Rows && owner[r * Columns + c] == player;

        var winning = new SortedSet<int>();
        foreach (var (dc, dr) in Directions)
        {
            var (c, r) = (column, row);
            while (Mine(c - dc, r - dr)) (c, r) = (c - dc, r - dr);
            var line = new List<int>();
            for (; Mine(c, r); (c, r) = (c + dc, r + dr)) line.Add(r * Columns + c);
            if (line.Count >= 4) winning.UnionWith(line);
        }
        return winning.Count > 0 ? [.. winning] : null;
    }
}
