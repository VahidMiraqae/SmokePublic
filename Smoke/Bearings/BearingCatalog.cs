namespace Smoke.Bearings;

/// <summary>
/// The local catalogue: metric deep groove ball bearings of ISO dimension series 62 and 63, bore 10 to 50 mm.
/// </summary>
/// <remarks>
/// Only what holds for every vendor is written here. Load ratings and limiting speeds differ per manufacturer and per
/// edition of its catalogue, so they stay empty until they can be entered from one, vendor by vendor. The suffixes are
/// the vendors' naming conventions, not checked per size.
/// </remarks>
public static class BearingCatalog
{
    public const string DeepGrooveBall = "Deep groove ball";

    private static readonly string[] Vendors = ["SKF", "FAG", "NSK", "NTN", "Koyo", "Nachi"];

    private static readonly string[] Suffixes =
    [
        "SKF: -2Z shielded, -2RSH or -2RS1 sealed",
        "FAG: -2Z shielded, -2RSR sealed",
        "NSK: ZZ shielded, DDU sealed",
        "NTN: ZZ shielded, LLU sealed",
        "Koyo: ZZ shielded, 2RS sealed",
        "Nachi: ZZE shielded, -2NSE sealed",
    ];

    public static readonly IReadOnlyList<Bearing> All =
    [
        Row("6200", 10, 30, 9), Row("6201", 12, 32, 10), Row("6202", 15, 35, 11), Row("6203", 17, 40, 12),
        Row("6204", 20, 47, 14), Row("6205", 25, 52, 15), Row("6206", 30, 62, 16), Row("6207", 35, 72, 17),
        Row("6208", 40, 80, 18), Row("6209", 45, 85, 19), Row("6210", 50, 90, 20),

        Row("6300", 10, 35, 11), Row("6301", 12, 37, 12), Row("6302", 15, 42, 13), Row("6303", 17, 47, 14),
        Row("6304", 20, 52, 15), Row("6305", 25, 62, 17), Row("6306", 30, 72, 19), Row("6307", 35, 80, 21),
        Row("6308", 40, 90, 23), Row("6309", 45, 100, 25), Row("6310", 50, 110, 27),
    ];

    public static Bearing? Find(string? id) => All.FirstOrDefault(b => string.Equals(b.Id, id?.Trim(), StringComparison.OrdinalIgnoreCase));

    private static Bearing Row(string id, int bore, int outer, int width) => new()
    {
        Id = id, Type = DeepGrooveBall, Series = id[..2], Bore = bore, OuterDiameter = outer, Width = width,
        Vendors = Vendors, Suffixes = Suffixes,
    };
}
