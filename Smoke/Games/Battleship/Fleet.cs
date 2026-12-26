using System.Security.Cryptography;
using System.Text;

namespace Smoke.Games.Battleship;

/// <summary>Cells run from 0 (A1, top left) to 99 (J10), row by row. Cell is the ship's top or left end.</summary>
public sealed record Ship(int Cell, int Length, bool Vertical)
{
    public int[] Cells() => [.. Enumerable.Range(0, Length).Select(i => Cell + i * (Vertical ? Fleet.Size : 1))];
}

/// <summary>What a shot did. Sunk holds all cells of the ship when this shot was the last one it could take.</summary>
public sealed record Answer(bool Hit, int[]? Sunk = null);

public static class Fleet
{
    public const int Size = 10, Cells = Size * Size;
    public static readonly int[] Lengths = [5, 4, 3, 3, 2];
    public static readonly int TotalCells = Lengths.Sum();

    /// <summary>The right ships, inside the grid and not overlapping. They may touch.</summary>
    public static bool IsValid(IReadOnlyList<Ship>? fleet)
    {
        if (fleet is null || fleet.Any(s => s is null) || !fleet.Select(s => s.Length).OrderDescending().SequenceEqual(Lengths)) return false;
        var taken = new HashSet<int>();
        return fleet.All(ship => Fits(ship) && ship.Cells().All(taken.Add));
    }

    public static bool Fits(Ship ship) =>
        ship.Cell is >= 0 and < Cells && (ship.Vertical ? ship.Cell / Size : ship.Cell % Size) + ship.Length <= Size;

    public static Ship[] Random(Random random)
    {
        var fleet = new List<Ship>();
        var taken = new HashSet<int>();
        foreach (var length in Lengths)
        {
            Ship ship;
            do ship = new Ship(random.Next(Cells), length, random.Next(2) == 0);
            while (!Fits(ship) || ship.Cells().Any(taken.Contains));
            taken.UnionWith(ship.Cells());
            fleet.Add(ship);
        }
        return [.. fleet];
    }

    /// <summary>The truthful answers to a series of shots at a fleet.</summary>
    public static Answer[] Judge(IReadOnlyList<Ship> fleet, IReadOnlyList<int> shots)
    {
        var ships = fleet.Select(s => s.Cells()).ToArray();
        var fired = new HashSet<int>();
        return [.. shots.Select(shot =>
        {
            fired.Add(shot);
            var ship = ships.FirstOrDefault(s => s.Contains(shot));
            return new Answer(ship is not null, ship is not null && ship.All(fired.Contains) ? ship : null);
        })];
    }

    public static bool IsDestroyed(IEnumerable<Answer> answers) => answers.Count(a => a.Hit) >= TotalCells;

    /// <summary>
    /// A fingerprint sent to the opponent before the first shot. It gives nothing away, thanks to the random salt,
    /// but at the end it proves that the ships were not moved.
    /// </summary>
    public static string Commit(IEnumerable<Ship> fleet, string salt)
    {
        var text = salt + "|" + string.Join(';', fleet.Select(s => $"{s.Cell},{s.Length},{(s.Vertical ? 'v' : 'h')}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
