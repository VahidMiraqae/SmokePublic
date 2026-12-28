namespace Smoke.Bearings;

/// <summary>One catalogue row. Dimensions are in millimetres and are the same for every vendor; ratings are not.</summary>
public sealed record Bearing
{
    /// <summary>The designation, for example 6204. A standard bearing carries the same one at every vendor.</summary>
    public required string Id { get; init; }

    public string Designation => Id;

    /// <summary>The kind of bearing; see <see cref="BearingCatalog.DeepGrooveBall"/>.</summary>
    public required string Type { get; init; }

    /// <summary>The ISO dimension series: 62 (light) or 63 (medium).</summary>
    public required string Series { get; init; }

    /// <summary>Shaft diameter, mm.</summary>
    public required int Bore { get; init; }

    /// <summary>Housing diameter, mm.</summary>
    public required int OuterDiameter { get; init; }

    /// <summary>Width of the rings, mm.</summary>
    public required int Width { get; init; }

    /// <summary>Basic dynamic load rating C in kN, or null when it is not known.</summary>
    public double? DynamicLoadC { get; init; }

    /// <summary>Basic static load rating C0 in kN, or null when it is not known.</summary>
    public double? StaticLoadC { get; init; }

    /// <summary>Limiting speed with grease in rpm, or null when it is not known.</summary>
    public int? LimitingSpeedGrease { get; init; }

    /// <summary>Limiting speed with oil in rpm, or null when it is not known.</summary>
    public int? LimitingSpeedOil { get; init; }

    /// <summary>Who sells it under this designation.</summary>
    public IReadOnlyList<string> Vendors { get; init; } = [];

    /// <summary>What each vendor adds to the designation for the shielded and the sealed version.</summary>
    public IReadOnlyList<string> Suffixes { get; init; } = [];
}
