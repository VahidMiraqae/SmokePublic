using Smoke.Games.Chess;

namespace Smoke.Games.Battleship;

/// <summary>Computer opponent. It sees only its own shots and their answers, never the player's ships.</summary>
public static class Gunner
{
    public static int ChooseShot(Level level, IReadOnlyList<int> shots, IReadOnlyList<Answer> answers, Random random)
    {
        var fired = shots.ToHashSet();
        var open = Enumerable.Range(0, Fleet.Cells).Where(c => !fired.Contains(c)).ToArray();
        var sunk = answers.Where(a => a.Sunk is not null).SelectMany(a => a.Sunk!).ToHashSet();
        var wounded = shots.Where((c, i) => answers[i].Hit && !sunk.Contains(c)).ToHashSet();

        // Easy often forgets to follow up on a hit, and only Hard works out where the remaining ships still fit.
        var careless = level == Level.Easy && random.Next(2) == 0;
        if (careless || (level != Level.Hard && wounded.Count == 0)) return open[random.Next(open.Length)];

        var remaining = Fleet.Lengths.ToList();
        foreach (var answer in answers) if (answer.Sunk is { } ship) remaining.Remove(ship.Length);
        var blocked = shots.Where((c, i) => !answers[i].Hit).Concat(sunk).ToHashSet();

        // Counts in how many ways the remaining ships could cover each square; covering known hits weighs far more.
        var chances = new long[Fleet.Cells];
        foreach (var length in remaining)
            for (var cell = 0; cell < Fleet.Cells; cell++)
                foreach (var vertical in (ReadOnlySpan<bool>)[false, true])
                {
                    var ship = new Ship(cell, length, vertical);
                    if (!Fleet.Fits(ship)) continue;
                    var cells = ship.Cells();
                    if (cells.Any(blocked.Contains)) continue;
                    var covered = cells.Count(wounded.Contains);
                    if (wounded.Count > 0 && covered == 0) continue;
                    var weight = (long)Math.Pow(20, covered);
                    foreach (var c in cells) if (!wounded.Contains(c)) chances[c] += weight;
                }
        var best = open.Max(c => chances[c]);
        var candidates = open.Where(c => chances[c] == best).ToArray();
        return candidates[random.Next(candidates.Length)];
    }
}
