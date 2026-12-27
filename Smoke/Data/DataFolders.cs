using System.IO;

namespace Smoke.Data;

/// <summary>
/// The two Windows folders everything Smoke stores sits under. This is the only place that asks Windows for them, so a
/// test run or a development host can be pointed at a folder of its own and never touches the real workspace.
/// </summary>
public static class DataFolders
{
    /// <summary>Environment variable naming a folder to use instead of the user's profile. Read once, at the first use.</summary>
    public const string OverrideVariable = "SMOKE_DATA_ROOT";

    private static readonly string? Override = ReadOverride();

    /// <summary>True when this process keeps its data somewhere other than the user's profile.</summary>
    public static bool IsOverridden => Override is not null;

    /// <summary>%LocalAppData%, or the "local" folder of the override.</summary>
    public static string Local { get; } = Override is null
        ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        : Path.Combine(Override, "local");

    /// <summary>%AppData%, or the "roaming" folder of the override.</summary>
    public static string Roaming { get; } = Override is null
        ? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)
        : Path.Combine(Override, "roaming");

    private static string? ReadOverride()
    {
        var value = Environment.GetEnvironmentVariable(OverrideVariable);
        return string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value);
    }
}
