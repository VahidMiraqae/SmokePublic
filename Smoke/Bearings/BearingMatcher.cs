using System.Globalization;

namespace Smoke.Bearings;

/// <summary>What the bearing has to do. Everything left out does not matter. Lengths in mm, speed in rpm, load in kN.</summary>
public sealed record BearingNeeds(
    string? Type = null,
    double? BoreMin = null,
    double? BoreMax = null,
    double? OdMax = null,
    double? WidthMax = null,
    double? SpeedMin = null,
    double? LoadMin = null,
    string? Q = null);

public sealed record ScoredBearing(Bearing Bearing, double Score, IReadOnlyList<string> Reasons);

/// <summary>
/// Ranks catalogue rows against what is needed. A row that is known to miss a need is left out. A rating that is not
/// known neither leaves a row out nor counts as met: it costs points and the reasons say so. Among rows that are
/// otherwise equal the smaller bearing comes first.
/// </summary>
public static class BearingMatcher
{
    private const double UnknownCost = 25;
    private const double SizeCost = 20;

    public static List<ScoredBearing> Recommend(IReadOnlyList<Bearing> catalog, BearingNeeds needs)
    {
        var matches = Filter(catalog, needs);
        if (matches.Count == 0) return [];
        var smallest = matches.Min(Volume);
        var largest = matches.Max(Volume);

        return matches.Select(b =>
            {
                var reasons = new List<string>();
                var score = 100.0;
                if (needs.BoreMin is not null || needs.BoreMax is not null) reasons.Add($"Bore {b.Bore} mm fits");
                if (needs.OdMax is { } od) reasons.Add($"Outside diameter {b.OuterDiameter} mm is within {Text(od)} mm");
                if (needs.WidthMax is { } width) reasons.Add($"Width {b.Width} mm is within {Text(width)} mm");
                if (needs.LoadMin is { } load) Rating("Dynamic load", b.DynamicLoadC, load, "kN");
                if (needs.SpeedMin is { } speed) Rating("Speed", Speed(b), speed, "rpm");
                if (matches.Count > 1 && Volume(b) == smallest) reasons.Add("Smallest of the matches");
                if (largest > smallest) score -= SizeCost * (Volume(b) - smallest) / (largest - smallest);
                return new ScoredBearing(b, Math.Round(score, 1), reasons);

                void Rating(string name, double? known, double needed, string unit)
                {
                    if (known is { } value) { reasons.Add($"{name} rating {Text(value)} {unit} covers {Text(needed)} {unit}"); return; }
                    score -= UnknownCost;
                    reasons.Add($"{name} rating is unknown: check {Text(needed)} {unit} in the vendor catalogue");
                }
            })
            .OrderByDescending(s => s.Score).ThenBy(s => s.Bearing.Bore).ThenBy(s => s.Bearing.Id, StringComparer.Ordinal).ToList();
    }

    public static List<Bearing> Filter(IReadOnlyList<Bearing> catalog, BearingNeeds needs) => catalog.Where(b => Fits(b, needs)).ToList();

    /// <summary>What to say beside the results; when there are none, which need to relax.</summary>
    public static List<string> Notes(IReadOnlyList<Bearing> catalog, BearingNeeds needs)
    {
        if (Filter(catalog, needs).Count > 0) return [];
        if (needs.BoreMin > needs.BoreMax) return ["The smallest bore is larger than the largest bore."];

        var notes = new List<string>();
        var bores = catalog.Select(b => b.Bore).Distinct().Order().ToList();
        if (bores.Count > 0 && !bores.Any(bore => bore >= (needs.BoreMin ?? 0) && bore <= (needs.BoreMax ?? double.MaxValue)))
            notes.Add($"Nothing matches: no bearing in the local catalogue has that bore. It holds {string.Join(", ", bores)} mm.");

        Relax("the bore", needs.BoreMin is not null || needs.BoreMax is not null, needs with { BoreMin = null, BoreMax = null });
        Relax("the largest outside diameter", needs.OdMax is not null, needs with { OdMax = null });
        Relax("the largest width", needs.WidthMax is not null, needs with { WidthMax = null });
        Relax("the lowest load rating", needs.LoadMin is not null, needs with { LoadMin = null });
        Relax("the lowest speed", needs.SpeedMin is not null, needs with { SpeedMin = null });
        Relax("the text", !string.IsNullOrWhiteSpace(needs.Q), needs with { Q = null });
        if (notes.Count == 0) notes.Add("Nothing matches. Relax more than one limit; the bore is the hardest one.");
        return notes;

        void Relax(string name, bool asked, BearingNeeds without)
        {
            if (!asked) return;
            var count = Filter(catalog, without).Count;
            if (count > 0) notes.Add($"Without {name}, {count} {(count == 1 ? "bearing matches" : "bearings match")}.");
        }
    }

    private static bool Fits(Bearing b, BearingNeeds needs) =>
        (string.IsNullOrWhiteSpace(needs.Type) || string.Equals(b.Type, needs.Type.Trim(), StringComparison.OrdinalIgnoreCase))
        && !(b.Bore < needs.BoreMin) && !(b.Bore > needs.BoreMax)
        && !(b.OuterDiameter > needs.OdMax) && !(b.Width > needs.WidthMax)
        // A comparison with an unknown rating is false, so it never leaves a row out.
        && !(b.DynamicLoadC < needs.LoadMin) && !(Speed(b) < needs.SpeedMin)
        && Mentions(b, needs.Q);

    private static bool Mentions(Bearing b, string? text) =>
        string.IsNullOrWhiteSpace(text)
        || b.Designation.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
        || b.Vendors.Any(v => v.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The higher of the known limiting speeds: a need above the grease limit can still be met with oil.</summary>
    private static double? Speed(Bearing b) =>
        b.LimitingSpeedGrease is null && b.LimitingSpeedOil is null ? null : Math.Max(b.LimitingSpeedGrease ?? 0, b.LimitingSpeedOil ?? 0);

    private static double Volume(Bearing b) => (double)b.OuterDiameter * b.OuterDiameter * b.Width;

    private static string Text(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
